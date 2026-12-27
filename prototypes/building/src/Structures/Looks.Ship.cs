using System;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// Furniture made for a ship (T7.40; owner, 25 Dec: "giving tables, beds and chairs and solid SciFi base variants for ships. And something to replace
/// bookshelves in sci fi spaces, too"): each piece one closed body down to the floor on a dark foot set back for one's toes, its edges cut, its pads and tops
/// let into it. Two ways to stand: upright sides, or a keel's, drawn in towards the floor. The sizes a body meets are the first style's.
/// The body takes the block's paint, so a room's family colours it; its pads keep their own cloth.
/// </summary>
public static partial class Looks
{
    const uint MOULD = 0xc4c3bb, KICK = 0x2c3036, INLAY = 0x5a4a40, PAD = 0x2f6466, PADL = 0x3d7a7b, GROOVE = 0x6f716d, WARM = 0xffdca8, GEAR = 0x8c949c;

    /// <summary>A closed body with its edges cut: <paramref name="c"/> off each but those on the floor side (<paramref name="low"/> false).</summary>
    static Part Mould(Sheet s, float x0, float y0, float z0, float x1, float y1, float z1, float c, uint col, bool low = false) =>
        s.Hull(col, Cut(x0, y0, z0, x1, y1, z1, c, low));

    static Vector3[] Cut(float x0, float y0, float z0, float x1, float y1, float z1, float c, bool low) =>
        (from x in new[] { (x0, 1), (x1, -1) } from y in new[] { (y0, 1), (y1, -1) } from z in new[] { (z0, 1), (z1, -1) }
         let flat = y.Item2 == 1 && !low
         from p in flat
             ? new[] { new Vector3(x.Item1 + x.Item2 * c, y.Item1, z.Item1), new Vector3(x.Item1, y.Item1, z.Item1 + z.Item2 * c) }
             : new[] { new Vector3(x.Item1, y.Item1 + y.Item2 * c, z.Item1 + z.Item2 * c), new Vector3(x.Item1 + x.Item2 * c, y.Item1, z.Item1 + z.Item2 * c), new Vector3(x.Item1 + x.Item2 * c, y.Item1 + y.Item2 * c, z.Item1) }
         select p).ToArray();

    /// <summary>A body drawn in towards the floor, a ship's keel: a rectangle at each height, its upright edges cut.</summary>
    static Part Keel(Sheet s, (float X0, float Z0, float X1, float Z1) foot, float y0, (float X0, float Z0, float X1, float Z1) top, float y1, float c, uint col)
    {
        static Vector3[] Ring((float X0, float Z0, float X1, float Z1) r, float y, float c) => new[]
        {
            new Vector3(r.X0 + c, y, r.Z0), new Vector3(r.X1 - c, y, r.Z0), new Vector3(r.X1, y, r.Z0 + c), new Vector3(r.X1, y, r.Z1 - c),
            new Vector3(r.X1 - c, y, r.Z1), new Vector3(r.X0 + c, y, r.Z1), new Vector3(r.X0, y, r.Z1 - c), new Vector3(r.X0, y, r.Z0 + c),
        };
        return s.Hull(col, Ring(foot, y0, c).Concat(Ring(top, y1, c)).ToArray());
    }

    /// <summary>A table's or desk's top: 5 cm, its edge cut, a dark laminate let in short of it.</summary>
    static void ShipTop(Sheet s, float x0, float z0, float x1, float z1)
    {
        Painted(s, () => Mould(s, x0, 0.70f, z0, x1, 0.75f, z1, 0.014f, MOULD, low: true));
        s.Plane(x0, 0.70f, z0, x1, 0.75f, z1);
        s.Rect("+y", 0.045f, 0.045f, x1 - x0 - 0.045f, z1 - z0 - 0.045f, INLAY);
        foreach (float u in Enumerable.Range(1, (int)MathF.Round(x1 - x0) - 1)) s.Rect("+y", u - 0.004f, 0.045f, u + 0.004f, z1 - z0 - 0.045f, KICK);
    }

    // ==================================================================== TABLES
    /// <summary>Upright: one body down the table's middle, a third of a metre in from each side that is sat at.</summary>
    static void ShipTable(Sheet s, float W, float H, float D)
    {
        ShipTop(s, 0, 0, W, D);
        float x0 = W < 2 ? 0.32f : 0.42f, z0 = D < 2 ? 0.33f : D * 0.34f;
        s.Box(x0 + 0.04f, 0, z0 + 0.04f, W - x0 - 0.04f, 0.06f, D - z0 - 0.04f, KICK);
        Painted(s, () => Mould(s, x0, 0.06f, z0, W - x0, 0.64f, D - z0, 0.025f, MOULD, low: true));
        s.Box(x0 - 0.06f, 0.64f, z0 - 0.06f, W - x0 + 0.06f, 0.70f, D - z0 + 0.06f, KICK); // (the top's own frame, in shadow)
        s.Plane(x0, 0.06f, z0, W - x0, 0.64f, D - z0);
        foreach (string face in new[] { "+z", "-z" }) s.Rect(face, 0.03f, 0.43f, W - 2 * x0 - 0.03f, 0.442f, GROOVE);
        foreach (string face in new[] { "+x", "-x" }) s.Rect(face, 0.03f, 0.43f, D - 2 * z0 - 0.03f, 0.442f, GROOVE);
    }

    /// <summary>A keel under the top, drawn in at the floor, where feet go.</summary>
    static void KeelTable(Sheet s, float W, float H, float D)
    {
        ShipTop(s, 0, 0, W, D);
        float m = D / 2, a = D < 2 ? 0.21f : D * 0.2f, b = D < 2 ? 0.12f : D * 0.12f, x0 = W < 2 ? 0.27f : 0.3f, x1 = W < 2 ? 0.36f : 0.62f;
        s.Box(x1 - 0.07f, 0, m - b - 0.07f, W - x1 + 0.07f, 0.045f, m + b + 0.07f, KICK);
        Painted(s, () => Keel(s, (x1, m - b, W - x1, m + b), 0.045f, (x0, m - a, W - x0, m + a), 0.66f, 0.03f, MOULD));
        s.Box(x0 - 0.05f, 0.66f, m - a - 0.05f, W - x0 + 0.05f, 0.70f, m + a + 0.05f, KICK);
    }

    // ==================================================================== DESKS
    /// <summary>A desk: its back a closed body to the floor, a slab at each free end, so one sits up to it with room for both legs. No drawers (owner, 13 Dec).</summary>
    static void ShipDesk(Sheet s, float W, float H, float D)
    {
        bool minus = s.Form is 1 or 3 or 6 or 7, plus = s.Form is 2 or 3 or 7;
        ShipTop(s, 0, 0, W, 0.8f);
        s.Box(minus ? 0 : 0.05f, 0, 0, plus ? W : W - 0.05f, 0.06f, 0.20f, KICK);
        Painted(s, () => s.Box(0, 0.06f, 0, W, 0.70f, 0.22f, MOULD));
        s.Rect("+z", minus ? 0 : 0.12f, 0.43f, plus ? W : W - 0.12f, 0.442f, GROOVE);
        foreach (var (end, x) in new[] { (!minus, 0f), (!plus, W - 0.08f) })
        {
            if (!end) continue;
            s.Box(x + (x == 0 ? 0.03f : 0), 0, 0.22f, x + (x == 0 ? 0.08f : 0.05f), 0.06f, 0.70f, KICK);
            Painted(s, () => s.Prism(new[] { (0.06f, 0.22f), (0.70f, 0.22f), (0.70f, 0.76f), (0.66f, 0.76f), (0.06f, 0.72f) }, x, x + 0.08f, MOULD));
        }
    }

    /// <summary>A desk on one keel at its back, drawn in towards the floor, nothing at its ends: 46 cm clear for a sitter's knees.</summary>
    static void KeelDesk(Sheet s, float W, float H, float D)
    {
        ShipTop(s, 0, 0, W, 0.8f);
        s.Box(W * 0.14f, 0, 0, W * 0.86f, 0.045f, 0.32f, KICK);
        Painted(s, () => s.Hull(MOULD, new[] { 0.06f, W - 0.06f }.SelectMany(x => new[] { new Vector3(x, 0.68f, 0), new Vector3(x, 0.68f, 0.36f), new Vector3(x, 0.60f, 0.36f) })
            .Concat(new[] { W * 0.18f, W * 0.82f }.SelectMany(x => new[] { new Vector3(x, 0.045f, 0), new Vector3(x, 0.045f, 0.22f) })).ToArray()));
        s.Box(0.1f, 0.68f, 0, W - 0.1f, 0.70f, 0.32f, KICK);
    }

    // ==================================================================== SEATS
    /// <summary>What a sitter meets, where the first style has it: a pad 0.45 up in a moulded pan, a back 0.88 high with its own pad.</summary>
    static void ShipPan(Sheet s, bool winged)
    {
        Painted(s, () =>
        {
            Mould(s, 0.262f, 0.35f, 0.485f, 0.738f, 0.425f, 0.975f, 0.02f, MOULD, low: true);
            Mould(s, 0.285f, 0.425f, 0.465f, 0.715f, 0.90f, 0.515f, 0.016f, MOULD, low: true);
            if (winged)
                foreach (float x in new[] { 0.262f, 0.713f })
                    s.Prism(new[] { (0.425f, 0.515f), (0.62f, 0.515f), (0.60f, 0.57f), (0.425f, 0.80f) }, x, x + 0.025f, MOULD);
        });
        s.Plane(0.285f, 0.425f, 0.465f, 0.715f, 0.90f, 0.515f); // (its back is what one sees at a table: a shell let into it, and a hold to pull it out by)
        s.Rect("-z", 0.04f, 0.05f, 0.39f, 0.435f, INLAY);
        s.Rect("-z", 0.13f, 0.375f, 0.30f, 0.41f, KICK);
        s.Box(0.297f, 0.425f, 0.535f, 0.703f, 0.45f, 0.955f, PAD);
        foreach (float v in new[] { 0.14f, 0.27f }) s.Rect("+y", 0.02f, v, 0.386f, v + 0.008f, PADL);
        s.Box(0.315f, 0.53f, 0.515f, 0.685f, 0.865f, 0.535f, PAD);
        foreach (float v in new[] { 0.11f, 0.22f }) s.Rect("+z", 0.02f, v, 0.35f, v + 0.008f, PADL);
    }

    /// <summary>A chair on an upright body, its foot set back so heels go under the seat.</summary>
    static void ShipSeat(Sheet s, float W, float H, float D)
    {
        s.Box(0.35f, 0, 0.56f, 0.65f, 0.05f, 0.80f, KICK);
        Painted(s, () => Mould(s, 0.315f, 0.05f, 0.52f, 0.685f, 0.35f, 0.845f, 0.025f, MOULD, low: true));
        s.Plane(0.315f, 0.05f, 0.52f, 0.685f, 0.35f, 0.845f);
        foreach (string face in new[] { "+x", "-x", "+z", "-z" }) s.Rect(face, 0.03f, 0.2f, (face[1] == 'z' ? 0.37f : 0.325f) - 0.03f, 0.21f, GROOVE);
        ShipPan(s, false);
    }

    /// <summary>A chair on a keel, its pan winged at the hips.</summary>
    static void KeelSeat(Sheet s, float W, float H, float D)
    {
        s.Box(0.34f, 0, 0.56f, 0.66f, 0.04f, 0.86f, KICK);
        Painted(s, () => Keel(s, (0.40f, 0.60f, 0.60f, 0.79f), 0.04f, (0.29f, 0.505f, 0.71f, 0.93f), 0.35f, 0.03f, MOULD));
        ShipPan(s, true);
    }

    // ==================================================================== BEDS
    /// <summary>A berth: a closed box to the floor, the mattress let into its top, a padded head with a reading light in it.</summary>
    static void ShipBed(Sheet s, float W, float H, float D)
    {
        s.Box(0.09f, 0, 0.05f, 0.91f, 0.06f, 1.91f, KICK);
        Painted(s, () => Mould(s, 0.03f, 0.06f, 0.0f, 0.97f, 0.42f, 1.98f, 0.02f, MOULD, low: true));
        s.Plane(0.03f, 0.06f, 0, 0.97f, 0.42f, 1.98f);
        foreach (string face in new[] { "+x", "-x" })
        {
            s.Rect(face, 0.03f, 0.25f, 1.95f, 0.262f, GROOVE);
            foreach (float u in new[] { 0.66f, 1.32f }) s.Rect(face, u - 0.006f, 0.02f, u + 0.006f, 0.25f, GROOVE);
        }
        Head(s);
        Bedding(s, 0.5f, 0.05f, 0.95f, PAD, PADL);
    }

    /// <summary>A berth on a keel, its sides drawn in towards the floor and raised beside the pillow.</summary>
    static void KeelBed(Sheet s, float W, float H, float D)
    {
        s.Box(0.17f, 0, 0.10f, 0.83f, 0.045f, 1.80f, KICK);
        Painted(s, () => Keel(s, (0.20f, 0.10f, 0.80f, 1.72f), 0.045f, (0.03f, 0.0f, 0.97f, 1.98f), 0.36f, 0.03f, MOULD));
        Painted(s, () => s.Box(0.03f, 0.36f, 0.0f, 0.97f, 0.42f, 1.98f, MOULD));
        Painted(s, () => { foreach (float x in new[] { 0.012f, 0.95f }) s.Prism(new[] { (0.40f, 0.045f), (0.70f, 0.045f), (0.70f, 0.30f), (0.52f, 0.62f), (0.40f, 0.62f) }, x, x + 0.038f, MOULD); });
        Head(s);
        Bedding(s, 0.5f, 0.05f, 0.95f, PAD, PADL);
    }

    /// <summary>A berth's head: a moulded panel, a pad let into it and a warm strip along its top.</summary>
    static void Head(Sheet s)
    {
        Painted(s, () => Mould(s, 0.05f, 0.42f, 0.0f, 0.95f, 0.88f, 0.05f, 0.014f, MOULD));
        s.Plane(0.05f, 0.42f, 0, 0.95f, 0.88f, 0.05f);
        s.Rect("+z", 0.06f, 0.10f, 0.84f, 0.34f, PAD);
        foreach (float u in new[] { 0.32f, 0.58f }) s.Rect("+z", u - 0.004f, 0.10f, u + 0.004f, 0.34f, PADL);
        s.Rect("+z", 0.2f, 0.385f, 0.7f, 0.405f, WARM, true);
    }

    // ==================================================================== IN PLACE OF A BOOKSHELF
    /// <summary>A wall body all three share: 0.42 deep, 1.9 high, on a dark foot, its hollow (<paramref name="v0"/> to <paramref name="v1"/> up its face) lit from above.</summary>
    static Sheet.Rec WallBody(Sheet s, float v0, float v1, float deep)
    {
        var (minus, plus) = Run(s);
        s.Box(minus ? 0 : 0.05f, 0, 0, plus ? 1 : 0.95f, 0.06f, 0.36f, KICK);
        Sheet.Rec at = default;
        Painted(s, () => at = s.HBox(minus ? 0 : 0.02f, 0.06f, 0, plus ? 1 : 0.98f, 1.9f, 0.42f, MOULD, new Sheet.Hollow("+z", R(0.06f, v0 - 0.06f, 0.90f, v1 - 0.06f), deep, KICK, INLAY))[0]);
        return at;
    }

    /// <summary>Stowage: a deep drawer under, a cupboard over, and between them an open place at hand height, lit. It opens as a locker does and holds things.</summary>
    static void StowWall(Sheet s, float W, float H, float D)
    {
        WallBody(s, 0.86f, 1.22f, 0.32f);
        s.Plane(0.02f, 0.06f, 0, 0.98f, 1.9f, 0.42f);
        foreach (var (y0, y1) in new[] { (0.12f, 0.44f), (0.47f, 0.80f), (1.28f, 1.84f) })
        {
            s.Plane(0.02f, 0.06f, 0, 0.98f, 1.9f, 0.42f); // (each front from the body's own face: a grip drawn moves it)
            LetIn(s, "+z", 0.05f, y0 - 0.06f, 0.91f, y1 - 0.06f, MOULD, GROOVE, 0.006f);
            float grip = y1 < 1 ? y1 - 0.09f : y0 + 0.05f;
            s.Box(0.36f, grip, 0.42f, 0.64f, grip + 0.028f, 0.44f, KICK);
        }
        s.Plane(0.02f, 0.06f, 0, 0.98f, 1.9f, 0.42f);
        s.Rect("+z", 0.08f, 1.172f, 0.88f, 1.19f, WARM, true);
        s.Fine = true;
        s.Frustum(1, 0.26f, 0.27f, 0.035f, 0.04f, 0.86f, 0.95f, CERAMIC, 14);                // a cup
        s.Box(0.44f, 0.86f, 0.16f, 0.72f, 0.90f, 0.36f, PAD);                                  // a case, and a smaller one on it
        s.Box(0.48f, 0.90f, 0.18f, 0.66f, 0.93f, 0.34f, CLAY);
        s.Fine = false;
    }

    /// <summary>The ship's board: her outline, and three bars that stand for her air, her power and her hull, over a closed cupboard.</summary>
    static void ShipBoard(Sheet s, float W, float H, float D)
    {
        WallBody(s, 0.98f, 1.76f, 0.05f);
        s.Plane(0.02f, 0.06f, 0, 0.98f, 1.9f, 0.37f);
        s.Rect("+z", 0.08f, 0.94f, 0.88f, 1.68f, PANE);
        // The ship from above, bow up: her hull in three sections, a strut and an engine pod to each side.
        s.Decal("+z", new[] { (0.435f, 1.51f), (0.525f, 1.51f), (0.515f, 1.60f), (0.495f, 1.645f), (0.465f, 1.645f), (0.445f, 1.60f) }, CYN, true);
        s.Decal("+z", new[] { (0.42f, 1.36f), (0.54f, 1.36f), (0.526f, 1.50f), (0.434f, 1.50f) }, CYN, true);
        s.Decal("+z", new[] { (0.435f, 1.225f), (0.525f, 1.225f), (0.54f, 1.35f), (0.42f, 1.35f) }, CYN, true);
        foreach (int side in new[] { -1, 1 })
        {
            float X(float x) => 0.48f + side * x;
            s.Rect("+z", MathF.Min(X(0.07f), X(0.115f)), 1.30f, MathF.Max(X(0.07f), X(0.115f)), 1.335f, CYN, true);
            s.Decal("+z", new[] { (X(0.125f), 1.215f), (X(0.185f), 1.215f), (X(0.185f), 1.40f), (X(0.165f), 1.44f), (X(0.145f), 1.44f), (X(0.125f), 1.40f) }, CYN, true);
        }
        foreach (var (k, share, col) in new[] { (0, 0.9f, CYN), (1, 0.7f, BAND), (2, 1f, GRN) })
        {
            float v = 1.12f - k * 0.065f;
            s.Rect("+z", 0.26f, v - 0.018f, 0.82f, v + 0.018f, HB);
            s.Rect("+z", 0.26f, v - 0.018f, 0.26f + 0.56f * share, v + 0.018f, col, true);
            s.Decal("+z", s.Disc("+z", 0.17f, v, 0.02f, 10), col, true);
        }
        s.Plane(0.02f, 0.06f, 0, 0.98f, 1.9f, 0.42f);
        foreach (var (u0, u1, grip) in new[] { (0.05f, 0.475f, 0.40f), (0.485f, 0.91f, 0.52f) })
        {
            s.Plane(0.02f, 0.06f, 0, 0.98f, 1.9f, 0.42f);
            LetIn(s, "+z", u0, 0.06f, u1, 0.84f, MOULD, GROOVE, 0.006f);
            s.Box(grip + 0.026f, 0.48f, 0.42f, grip + 0.054f, 0.68f, 0.44f, KICK);
        }
    }

    /// <summary>A suit's own bay: the suit stands on a step in a lit hollow, held at its back by a bracket, with the two hoses that fill its air and charge it.</summary>
    static void SuitBay(Sheet s, float W, float H, float D)
    {
        WallBody(s, 0.14f, 1.80f, 0.36f);
        s.Plane(0.02f, 0.06f, 0, 0.98f, 1.9f, 0.42f);
        s.Fine = true;
        s.Box(0.30f, 0.14f, 0.06f, 0.66f, 0.21f, 0.355f, GEAR); s.Box(0.40f, 1.08f, 0.06f, 0.56f, 1.20f, 0.13f, GEAR); // the step it stands on, the bracket it is held by
        Vector3 P(float x, float y, float z) => new(0.48f + x, y, 0.22f + z);
        void Mirrored(uint col, params (float X, float Y, float Z)[] of) { foreach (int k in new[] { -1, 1 }) s.Hull(col, of.Select(p => P(p.X * k, p.Y, p.Z)).ToArray()); }
        s.Hull(CERAMIC, Cut(0.33f, 0.92f, 0.13f, 0.63f, 1.36f, 0.32f, 0.045f, true));                                                       // its body
        s.Box(0.38f, 1.02f, 0.32f, 0.58f, 1.18f, 0.35f, GEAR); s.Rect("+z", 0.03f, 0.09f, 0.10f, 0.12f, GRN, true); s.Rect("+z", 0.03f, 0.04f, 0.15f, 0.06f, BAND, true); // the pack on its chest
        Mirrored(CERAMIC, (0.155f, 1.33f, -0.06f), (0.155f, 1.33f, 0.06f), (0.23f, 1.29f, -0.05f), (0.23f, 1.29f, 0.05f), (0.17f, 0.86f, -0.04f), (0.17f, 0.86f, 0.05f), (0.235f, 0.86f, -0.04f), (0.235f, 0.86f, 0.05f));  // arms
        Mirrored(HIDE, (0.165f, 0.86f, -0.045f), (0.165f, 0.86f, 0.055f), (0.24f, 0.86f, -0.045f), (0.24f, 0.86f, 0.055f), (0.175f, 0.76f, -0.03f), (0.23f, 0.76f, 0.04f), (0.175f, 0.76f, 0.04f), (0.23f, 0.76f, -0.03f)); // gloves
        Mirrored(CERAMIC, (0.01f, 0.92f, -0.08f), (0.01f, 0.92f, 0.08f), (0.145f, 0.92f, -0.08f), (0.145f, 0.92f, 0.08f), (0.025f, 0.40f, -0.06f), (0.025f, 0.40f, 0.06f), (0.13f, 0.40f, -0.06f), (0.13f, 0.40f, 0.06f));  // legs
        Mirrored(HIDE, (0.02f, 0.40f, -0.07f), (0.02f, 0.40f, 0.07f), (0.135f, 0.40f, -0.07f), (0.135f, 0.40f, 0.07f), (0.02f, 0.21f, -0.07f), (0.02f, 0.21f, 0.12f), (0.135f, 0.21f, -0.07f), (0.135f, 0.21f, 0.12f), (0.02f, 0.29f, 0.11f), (0.135f, 0.29f, 0.11f)); // boots
        s.Frustum(1, 0.48f, 0.22f, 0.10f, 0.10f, 1.36f, 1.40f, GEAR, 18);
        s.Frustum(1, 0.48f, 0.22f, 0.115f, 0.125f, 1.40f, 1.55f, CERAMIC, 18); s.Frustum(1, 0.48f, 0.22f, 0.125f, 0.07f, 1.55f, 1.65f, CERAMIC, 18); // its helmet
        s.Hull(BAND, new Vector3(0.40f, 1.44f, 0.325f), new Vector3(0.56f, 1.44f, 0.325f), new Vector3(0.40f, 1.56f, 0.325f), new Vector3(0.56f, 1.56f, 0.325f), new Vector3(0.42f, 1.45f, 0.352f), new Vector3(0.54f, 1.45f, 0.352f), new Vector3(0.42f, 1.55f, 0.352f), new Vector3(0.54f, 1.55f, 0.352f)); // and its glass
        s.Hose(0.014f, KICK, 0.05f, (0.56f, 1.10f, 0.335f), (0.70f, 1.10f, 0.335f), (0.78f, 1.45f, 0.2f), (0.78f, 1.45f, 0.06f));
        s.Hose(0.014f, HIDE, 0.05f, (0.40f, 1.10f, 0.335f), (0.26f, 1.10f, 0.335f), (0.18f, 1.45f, 0.2f), (0.18f, 1.45f, 0.06f));
        s.Fine = false;
        s.Plane(0.02f, 0.06f, 0, 0.98f, 1.9f, 0.42f);
        s.Rect("+z", 0.94f - 0.02f, 0.9f, 0.945f, 1.3f, CYN, true); // how full it is
    }
}
