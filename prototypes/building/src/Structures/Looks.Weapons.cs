using System;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// The guns and turrets, each its own form, and what each shows on its flanks, back, top and underside: its own working parts, so each is
/// told from the others from behind and from below too (<see cref="Sheet.On"/>; the owner's approved sheets, 17 Dec).
/// </summary>
public static partial class Looks
{
    const uint COPPER = 0xb87333;

    // ==================================================================== WEAPONS (cyan)
    // Shaped per weapon (owner, 12 Dec; docs ship-weapons-spec.md and weapons-sheet-src/weapons_sheet.py, option A): each its own
    // form, no tiers. Every weapon seals only its mount face (its underside), so its body stands in from its other faces.

    const float Rail = 0.1f, Inset = 0.08f;

    /// <summary>
    /// A fixed gun's mount rail and receiver, drawn at its own size (1 × 1 × its length, the sheet's +z its muzzle end): a rail the
    /// whole underside (its mount face, the only face it seals) and a plain steel receiver <paramref name="depth"/> long, set in from
    /// its other faces, a cyan stripe inlaid along its top. Returns the bore's height.
    /// </summary>
    static float Receiver(Sheet s, float W, float D, float depth, string gun)
    {
        s.Box(0, 0, 0, W, Rail, D, DP);
        Belly(s, gun, D);
        s.Box(Inset, Rail, 0, W - Inset, 1 - Inset, depth, ST);
        s.Rect("+y", 0.12f, 0.15f, 0.19f, depth - 0.15f, CYN, true);
        Body(s, gun, depth);
        return (Rail + 1 - Inset) / 2;
    }

    /// <summary>The gatling: a receiver two blocks long, a collar, and six open-bored barrels round a hub that spin up while it fires.</summary>
    static void GunGatling(Sheet s, float W, float H, float D)
    {
        float y = Receiver(s, W, D, 2f, "gatling"), x = W / 2;
        s.Frustum(2, x, y, 0.3f, 0.3f, 2f, 2.2f, DP);
        s.Moving = PartMotion.Spin(s.Point(x, y, 0), s.Axis(2), 14f);
        s.Frustum(2, x, y, 0.07f, 0.07f, 2.2f, 3.85f, DK, 12);
        for (int i = 0; i < 6; i++)
        {
            float bx = x + 0.16f * MathF.Cos(MathF.Tau * i / 6), by = y + 0.16f * MathF.Sin(MathF.Tau * i / 6);
            s.Frustum(2, bx, by, 0.055f, 0.055f, 2.2f, D, BORE, 12, runsOn: true);
            s.Bore(2, bx, by, 0.03f, 0.055f, BORE, D, 0.3f, 12);
        }
        s.Frustum(2, x, y, 0.25f, 0.25f, 2.9f, 2.98f, DP);
        s.Frustum(2, x, y, 0.25f, 0.25f, 3.55f, 3.65f, DP);
        s.Moving = null;
    }

    /// <summary>The cannon, drawn as the railgun: a receiver three blocks long, one long barrel on a support, a muzzle brake.</summary>
    static void GunCannon(Sheet s, float W, float H, float D)
    {
        float y = Receiver(s, W, D, 3f, "cannon"), x = W / 2;
        s.Frustum(2, x, y, 0.13f, 0.13f, 3f, 5.84f, BORE, runsOn: true);
        s.Frustum(2, x, y, 0.2f, 0.2f, 4.3f, 4.5f, DP);
        s.Box(x - 0.06f, Rail, 4.34f, x + 0.06f, y - 0.15f, 4.46f, DP);
        s.Frustum(2, x, y, 0.2f, 0.2f, 5.6f, 5.78f, DP);
        s.Frustum(2, x, y, 0.2f, 0.2f, 5.84f, D, DP, runsOn: true);
        s.Bore(2, x, y, 0.07f, 0.2f, DP, D, 0.5f, 24);
    }

    /// <summary>The rocket launcher: a box launcher with four tubes open at its front.</summary>
    static void GunRocket(Sheet s, float W, float H, float D)
    {
        s.Box(0, 0, 0, W, Rail, D, DP);
        Belly(s, "rocket", D);
        float x0 = Inset, y0 = Rail;
        var tubes = new[] { (0.3f, 0.3f), (0.7f, 0.3f), (0.3f, 0.72f), (0.7f, 0.72f) }
            .Select(c => new Sheet.Hollow("+z", s.Disc("+z", c.Item1 - x0, c.Item2 - y0, 0.16f, 16), 1.4f, HB, BOREHOLE, Bore: true)).ToArray();
        s.HBox(x0, y0, 0, W - Inset, 1 - Inset, D, ST, tubes);
        s.Rect("+y", 0.12f, 0.2f, 0.19f, D - 0.2f, CYN, true);
        Body(s, "rocket", D);
    }

    /// <summary>The laser: a housing, then a stepped emitter ringed with ribs, and its lens lit at the end.</summary>
    static void GunLaser(Sheet s, float W, float H, float D)
    {
        float y = Receiver(s, W, D, 2.2f, "laser"), x = W / 2;
        s.Frustum(2, x, y, 0.32f, 0.32f, 2.2f, 2.3f, DP);
        s.Frustum(2, x, y, 0.24f, 0.24f, 2.3f, 3f, BORE);
        foreach (float t in new[] { 2.35f, 2.55f, 2.75f }) s.Frustum(2, x, y, 0.3f, 0.3f, t, t + 0.08f, DK, caps: false);
        s.Frustum(2, x, y, 0.2f, 0.2f, 3f, 3.75f, DP);
        s.Frustum(2, x, y, 0.17f, 0.17f, 3.75f, D, DK, glowCap: CYN);
    }

    /// <summary>The salvage laser, the mining laser on a fixed mount: a receiver two blocks long, then its working end.</summary>
    static void GunSalvage(Sheet s, float W, float H, float D)
    {
        float y = Receiver(s, W, D, 2f, "salvage");
        ModeLights(s, "+x", 0.3f, 0.6f);
        SalvageEnd(s, 1, W / 2, y, 2f, D);
    }

    /// <summary>
    /// The salvage laser's working end, k times the fixed gun's (1 m across), on the front of the box just drawn: twin prongs from
    /// z0 to the front above and below the bore line (x, y), the emitter between them, and its beam to the prongs' tips.
    /// </summary>
    static void SalvageEnd(Sheet s, float k, float x, float y, float z0, float D)
    {
        foreach (float dy in new[] { -0.41f, 0.28f }) s.Box(x - 0.2f * k, y + dy * k, z0, x + 0.2f * k, y + (dy + 0.13f) * k, D, DP);
        s.Frustum(2, x, y, 0.15f * k, 0.15f * k, z0, z0 + 0.45f * k, DK, glowCap: VIO);
        Beam(s, x, y, z0 + 0.45f * k, D - 0.02f);
    }

    /// <summary>A laser's beam, from its emitter to the prongs' tips: fine and lit, pulsing.</summary>
    static void Beam(Sheet s, float x, float y, float z0, float z1)
    {
        var moving = s.Moving;
        s.Moving = moving ?? PartMotion.Pulse(3f);
        s.Fine = true;
        s.Box(x - 0.03f, y - 0.03f, z0, x + 0.03f, y + 0.03f, z1, VIO, glow: true);
        s.Fine = false;
        s.Moving = moving;
    }

    /// <summary>
    /// A turret's still part and its ring, drawn at its own size (the sheet's +z its zero bearing): a plain steel mount plate
    /// filling its footprint (its mount face, the only face it seals) with cyan marks inlaid at its corners, the ring's lower race,
    /// and, yawing from here on, the turntable riding on it. Returns the middle.
    /// </summary>
    static float Mount(Sheet s, string gun, float W, float D, float plate, float top, float r)
    {
        float c = W / 2;
        s.Box(0, 0, 0, W, plate, D, ST);
        foreach (var (u, v) in new[] { (0.1f, 0.1f), (W - 0.3f, 0.1f), (0.1f, D - 0.3f), (W - 0.3f, D - 0.3f) }) s.Rect("+y", u, v, u + 0.2f, v + 0.2f, CYN, true);
        Beneath(s, gun, W, plate);
        s.Frustum(1, c, c, r, r, plate, top - 0.08f, DK);
        s.Moving = PartMotion.Yaw(s.Point(c, 0, c), s.Axis(1));
        s.Frustum(1, c, c, r - 0.06f, r - 0.06f, top - 0.08f, top, ST);
        return c;
    }

    /// <summary>
    /// A turret's head, yawing: plain steel from z0 to z1 along its bearing (from the middle), hw each side, y0 to y1, with its pitch
    /// slot, sw each side of the middle, cut down to fy and back to zb, open through its front and its roof so its barrels swing up
    /// clear of it; the trunnions' bosses on the slot's walls at the pivot's height pv, cyan stripes inlaid along its flanks, its own works in its back (<see cref="Rear"/>) and flanks (<see cref="Flank"/>).
    /// </summary>
    static void Head(Sheet s, string gun, float c, float z0, float z1, float hw, float y0, float y1, float sw, float fy, float zb, float pv)
    {
        s.Box(c - hw, y0, c + z0, c + hw, fy, c + z1, ST);
        s.Box(c - sw, fy, c + z0, c + sw, y1, c + zb, ST);
        Rear(s, gun, 2 * sw, y1 - fy);
        float len = z1 - z0, h = y1 - fy, boss = MathF.Min(0.3f, MathF.Min(y1 - pv, pv - fy) - 0.03f);
        s.Box(c - hw, fy, c + z0, c - sw, y1, c + z1, ST);
        s.Rect("-x", 0.1f, h - 0.2f, len - 0.1f, h - 0.12f, CYN, true).Finish = ReadyLamp;
        s.Decal("+x", s.Disc("+x", z1, pv - fy, boss), DK);
        Flank(s, gun, false, len, h, hw - sw);
        s.Box(c + sw, fy, c + z0, c + hw, y1, c + z1, ST);
        s.Rect("+x", 0.1f, h - 0.2f, len - 0.1f, h - 0.12f, CYN, true).Finish = ReadyLamp;
        s.Decal("-x", s.Disc("-x", -z0, pv - fy, boss), DK);
        Flank(s, gun, true, len, h, hw - sw);
        float sign = MathF.Min(0.32f, hw - sw - 0.08f);
        s.Warn((hw - sw + sign) / 2, h - 0.3f, sign);
    }

    /// <summary>
    /// From here on its pieces pitch about the pivot at <paramref name="pv"/> on the yaw's axis, least to most (degrees), and yaw with
    /// the head: first the trunnion, a drum of radius <paramref name="r"/> across the slot (sw each side), its ends turning on the slot's walls.
    /// </summary>
    static void Pitch(Sheet s, float c, float pv, float least, float most, float sw, float r)
    {
        s.Moving = PartMotion.Pitch(s.Point(c, pv, c), -s.Axis(0), least * MathF.PI / 180f, most * MathF.PI / 180f);
        if (r > 0) s.Frustum(0, pv, c, r, r, c - sw, c + sw, DP, 20);
    }

    /// <summary>A barrel along the bearing at (x, y), r round, from z0 to z1 where its muzzle piece (brake, flash hider) takes over, a cyan band at <paramref name="band"/>.</summary>
    static void Barrel(Sheet s, float x, float y, float r, float z0, float z1, float band)
    {
        s.Frustum(2, x, y, r, r, z0, z1, BORE, 14, runsOn: true);
        s.Frustum(2, x, y, r + 0.015f, r + 0.015f, band, band + 0.06f, CYN, 14, caps: false);
    }

    /// <summary>The minigun turret, 3 × 3 × 3: a rotary of six barrels on its cradle that spins up while it fires, like the gatling.</summary>
    static void TurMinigun(Sheet s, float W, float H, float D)
    {
        float c = Mount(s, "minigun", W, D, 0.2f, 0.5f, 1.2f), pv = 1.05f;
        Head(s, "minigun", c, -0.75f, 0.55f, 0.55f, 0.5f, 1.4f, 0.3f, 0.75f, -0.3f, pv);
        Pitch(s, c, pv, -10, 80, 0.3f, 0.22f);
        s.Frustum(2, c, pv, 0.1f, 0.1f, c, c + 0.32f, DK, 16);
        s.Moving = PartMotion.Spin(s.Point(c, pv, 0), s.Axis(2), 14f) with { Rides = MotionKind.Pitch };
        s.Frustum(2, c, pv, 0.06f, 0.06f, c + 0.32f, c + 1.36f, DK, 12);
        for (int i = 0; i < 6; i++)
        {
            float bx = c + 0.1f * MathF.Cos(MathF.Tau * i / 6), by = pv + 0.1f * MathF.Sin(MathF.Tau * i / 6);
            s.Frustum(2, bx, by, 0.035f, 0.035f, c + 0.32f, c + 1.45f, BORE, 10, runsOn: true);
            s.Bore(2, bx, by, 0.018f, 0.035f, BORE, c + 1.45f, 0.15f, 10);
        }
        s.Frustum(2, c, pv, 0.15f, 0.15f, c + 0.32f, c + 0.46f, DP, 16);
        s.Frustum(2, c, pv, 0.15f, 0.15f, c + 0.86f, c + 0.92f, CYN, 16, caps: false);
        s.Frustum(2, c, pv, 0.15f, 0.15f, c + 1.2f, c + 1.28f, DP, 16);
        s.Moving = null;
    }

    /// <summary>The flak turret, 3 × 3 × 3: a breech block on its cradle and four short barrels in a square, each with a muzzle brake.</summary>
    static void TurFlak(Sheet s, float W, float H, float D)
    {
        float c = Mount(s, "flak", W, D, 0.2f, 0.5f, 1.2f), pv = 1.15f;
        Head(s, "flak", c, -0.85f, 0.6f, 0.65f, 0.5f, 1.55f, 0.38f, 0.75f, -0.33f, pv);
        Pitch(s, c, pv, -10, 80, 0.38f, 0.25f);
        s.Box(c - 0.3f, pv - 0.26f, c + 0.1f, c + 0.3f, pv + 0.26f, c + 0.55f, DP);
        foreach (float x in new[] { -0.12f, 0.12f })
            foreach (float y in new[] { -0.12f, 0.12f })
            {
                Barrel(s, c + x, pv + y, 0.055f, c + 0.55f, c + 1.18f, c + 0.8f);
                s.Frustum(2, c + x, pv + y, 0.08f, 0.08f, c + 1.18f, c + 1.32f, DP, 12, runsOn: true);
                s.Bore(2, c + x, pv + y, 0.03f, 0.08f, DP, c + 1.32f, 0.3f, 12);
                s.Frustum(2, c + x, pv + y, 0.085f, 0.085f, c + 1.22f, c + 1.26f, HB, 12, caps: false);
            }
        s.Moving = null;
    }

    /// <summary>Point defence, 2 × 2 × 3: a compact head, a radar dome over its back, a short gun.</summary>
    static void TurPd(Sheet s, float W, float H, float D)
    {
        float c = Mount(s, "pd", W, D, 0.15f, 0.4f, 0.8f), pv = 0.8f;
        Head(s, "pd", c, -0.45f, 0.45f, 0.4f, 0.4f, 1.25f, 0.17f, 0.6f, -0.2f, pv);
        float r = 0.25f, back = c - 0.2f;
        for (int i = 0; i < 4; i++)
        {
            float a0 = MathF.PI / 2 * i / 4, a1 = MathF.PI / 2 * (i + 1) / 4;
            s.Frustum(1, c, back, r * MathF.Cos(a0), r * MathF.Cos(a1), 1.25f + r * MathF.Sin(a0), 1.25f + r * MathF.Sin(a1), i == 1 ? CYN : LT, 20);
        }
        Pitch(s, c, pv, -5, 55, 0.17f, 0.16f);
        Barrel(s, c, pv, 0.08f, c + 0.1f, c + 0.8f, c + 0.6f);
        s.Frustum(2, c, pv, 0.1f, 0.1f, c + 0.8f, c + 0.93f, DP, 14, runsOn: true);
        s.Bore(2, c, pv, 0.045f, 0.1f, DP, c + 0.93f, 0.3f, 14);
        s.Moving = null;
    }

    /// <summary>The rocket turret, 3 × 3 × 3: a yoke on the turntable holding a launcher pod of four open tubes.</summary>
    static void TurRocket(Sheet s, float W, float H, float D)
    {
        float c = Mount(s, "rocket", W, D, 0.2f, 0.5f, 1.2f), pv = 1.15f;
        s.Box(c - 0.6f, 0.5f, c - 0.6f, c + 0.6f, 0.65f, c + 0.6f, ST);
        s.Rect("-z", 0.2f, 0.03f, 1f, 0.12f, DK);
        foreach (float x in new[] { c - 0.6f, c + 0.45f })
        {
            s.Box(x, 0.65f, c - 0.2f, x + 0.15f, pv + 0.2f, c + 0.2f, ST);
            Arm(s, x > c);
        }
        Pitch(s, c, pv, -10, 60, 0, 0);
        s.HBox(c - 0.45f, pv - 0.35f, c - 0.3f, c + 0.45f, pv + 0.35f, c + 1.08f, ST, new[] { (0.22f, 0.18f), (0.68f, 0.18f), (0.22f, 0.52f), (0.68f, 0.52f) }
            .Select(q => new Sheet.Hollow("+z", s.Disc("+z", q.Item1, q.Item2, 0.15f, 16), 0.9f, HB, BOREHOLE, Bore: true)).ToArray());
        Pod(s);
        s.Rect("+x", 0.1f, 0.55f, 1.28f, 0.62f, CYN, true).Finish = ReadyLamp;
        s.Rect("-x", 0.1f, 0.55f, 1.28f, 0.62f, CYN, true).Finish = ReadyLamp;
        s.Moving = null;
    }

    /// <summary>The mining and salvage turret, 3 × 3 × 3: the salvage laser's emitter and prongs on a head with its mode lights.</summary>
    static void TurSalvage(Sheet s, float W, float H, float D)
    {
        float c = Mount(s, "salvage", W, D, 0.2f, 0.5f, 1.2f), pv = 1.05f;
        Head(s, "salvage", c, -0.7f, 0.6f, 0.55f, 0.5f, 1.5f, 0.22f, 0.75f, -0.25f, pv);
        ModeLights(s, "+x", 0.4f, 0.2f);
        Pitch(s, c, pv, -10, 80, 0.22f, 0.2f);
        s.Frustum(2, c, pv, 0.15f, 0.15f, c, c + 0.8f, DK, glowCap: VIO);
        foreach (float y in new[] { pv + 0.1f, pv - 0.17f }) s.Box(c - 0.12f, y, c + 0.75f, c + 0.12f, y + 0.07f, c + 1.43f, DP);
        Beam(s, c, pv, c + 0.8f, c + 1.41f);
        s.Moving = null;
    }

    /// <summary>The plasma turret, 4 × 4 × 4: a heavy head, one fat barrel ringed with lit coils, its charge glowing at the bottom of its bore.</summary>
    static void TurPlasma(Sheet s, float W, float H, float D)
    {
        float c = Mount(s, "plasma", W, D, 0.25f, 0.6f, 1.7f), pv = 1.35f;
        Head(s, "plasma", c, -1.2f, 0.9f, 0.9f, 0.6f, 2f, 0.5f, 0.9f, -0.4f, pv);
        Pitch(s, c, pv, -10, 80, 0.5f, 0.35f);
        s.Box(c - 0.45f, pv - 0.3f, c + 0.3f, c + 0.45f, pv + 0.3f, c + 0.5f, DP);
        s.Frustum(2, c, pv, 0.2f, 0.2f, c + 0.5f, c + 1.75f, BORE, 20, runsOn: true);
        foreach (float t in new[] { 1.1f, 1.33f, 1.56f }) s.Frustum(2, c, pv, 0.24f, 0.24f, c + t, c + t + 0.08f, CYN, 20, glow: true, caps: false);
        s.Frustum(2, c, pv, 0.225f, 0.225f, c + 1.75f, c + 1.93f, DP, 20, runsOn: true);
        s.Bore(2, c, pv, 0.12f, 0.225f, DP, c + 1.93f, 0.45f, 20, glow: CYN);
        s.Moving = null;
    }

    /// <summary>The artillery turret, 5 × 5 × 5: a low, wide head, a large mantlet, one heavy barrel in a recoil sleeve with a muzzle brake.</summary>
    static void TurArtillery(Sheet s, float W, float H, float D)
    {
        float c = Mount(s, "artillery", W, D, 0.3f, 0.7f, 2.1f), pv = 1.5f;
        Head(s, "artillery", c, -1.5f, 1.1f, 1.4f, 0.7f, 1.85f, 0.55f, 0.98f, -0.5f, pv);
        Pitch(s, c, pv, -5, 75, 0.55f, 0.42f);
        s.Box(c - 0.5f, pv - 0.42f, c + 0.3f, c + 0.5f, pv + 0.42f, c + 0.55f, DP);
        s.Rect("+z", 0.08f, 0.1f, 0.2f, 0.74f, DK);
        s.Rect("+z", 0.8f, 0.1f, 0.92f, 0.74f, DK);
        s.Frustum(2, c, pv, 0.27f, 0.27f, c + 0.55f, c + 1.3f, ST, 20);
        s.Frustum(2, c, pv, 0.28f, 0.28f, c + 1.0f, c + 1.06f, CYN, 20, caps: false);
        Barrel(s, c, pv, 0.18f, c + 1.3f, c + 2.2f, c + 1.9f);
        s.Frustum(2, c, pv, 0.26f, 0.26f, c + 2.2f, c + 2.42f, DP, 20, runsOn: true);
        foreach (float t in new[] { 2.26f, 2.34f }) s.Frustum(2, c, pv, 0.265f, 0.265f, t, t + 0.04f, HB, 20, caps: false);
        s.Bore(2, c, pv, 0.1f, 0.26f, DP, c + 2.42f, 0.7f, 20);
        s.Moving = null;
    }

    // ==================================================================== what each side shows
    /// <summary>A round standing or lying: its case from t0 to its shoulder, its tip at t1.</summary>
    static void Shell(Sheet.Rec r, bool alongU, float c, float w, float rad, float t0, float t1, uint col)
    {
        float l = t1 - t0;
        if (l > 0) r.Turned(alongU, c, w, col, 12, (t0, rad), (t0 + l * 0.62f, rad), (t0 + l * 0.7f, rad * 0.72f), (t0 + l * 0.86f, rad * 0.6f), (t1, rad * 0.2f));
        else r.Turned(alongU, c, w, col, 12, (t1, rad * 0.2f), (t1 - l * 0.14f, rad * 0.6f), (t1 - l * 0.3f, rad * 0.72f), (t1 - l * 0.38f, rad), (t0, rad));
    }

    // ---- the fixed guns: the underside of the rail, then the receiver's flanks, back and top (a top's v from its front)

    static void Belly(Sheet s, string gun, float D)
    {
        switch (gun)
        {
            case "gatling":
            {
                s.Face("-y", "spent cases' chute");
                var c = s.On("-y").Cut(0.14f, 0.25f, 0.86f, 2.2f, 0.078f);
                for (int i = 0; i < 12; i++) c.Rod(true, 0.35f + i * 0.158f, 0.056f, 0.042f, 0.22f, 0.78f, i % 2 == 0 ? COPPER : MID);
                var k = s.On("-y").Cut(0.3f, 2.5f, 0.7f, 3.7f, 0.078f);
                foreach (float v in new[] { 2.62f, 2.98f, 3.34f }) k.Pad(0.36f, v, 0.64f, v + 0.24f, 0.05f);
                break;
            }
            case "cannon":
            {
                s.Face("-y", "copper bus bars");
                var c = s.On("-y").Cut(0.12f, 0.25f, 0.88f, D - 0.25f, 0.078f);
                foreach (float u in new[] { 0.2f, 0.62f }) c.Pad(u, 0.25f, u + 0.18f, D - 0.25f, 0.035f, COPPER);
                for (int i = 0; i < 7; i++) { float v = 0.55f + i * (D - 1.22f) / 6; c.Pad(0.15f, v, 0.85f, v + 0.12f, 0.06f); }
                break;
            }
            case "rocket":
                s.Face("-y", "blast louvres");
                s.On("-y").Cut(0.14f, 0.2f, 0.86f, D - 0.2f, 0.078f).Louvre(true, 0.14f, 0.24f, 0.86f, D - 0.24f, 11);
                break;
            case "laser":
            {
                s.Face("-y", "coolant pipe, there and back");
                var c = s.On("-y").Cut(0.12f, 0.2f, 0.88f, D - 0.2f, 0.078f);
                const int n = 13;
                float p = (D - 0.64f) / (n - 1);
                for (int i = 0; i < n; i++)
                {
                    float v = 0.32f + i * p;
                    c.Rod(true, v, 0.05f, 0.036f, 0.2f, 0.8f, LT);
                    if (i + 1 < n) c.Rod(false, i % 2 == 0 ? 0.764f : 0.236f, 0.05f, 0.036f, v, v + p, LT);
                }
                break;
            }
            case "salvage":
            {
                s.Face("-y", "slag grate");
                var c = s.On("-y").Cut(0.12f, 0.2f, 0.88f, D - 0.2f, 0.078f);
                for (int i = 0; i < 5; i++) c.Pad(0.19f + i * 0.14f, 0.2f, 0.25f + i * 0.14f, D - 0.2f, 0.035f);
                for (int i = 0; i < 9; i++) { float v = 0.36f + i * (D - 0.78f) / 8; c.Pad(0.12f, v, 0.88f, v + 0.06f, 0.06f, MID); }
                break;
            }
        }
    }

    static void Body(Sheet s, string gun, float depth)
    {
        const float m = 0.42f, h = 0.41f; // the back's middle
        switch (gun)
        {
            case "gatling":
            {
                s.Face("+z", "six barrels");
                s.Face("+x", "ammunition belt");
                var r = s.On("+x").Cut(0.25f, 0.06f, depth - 0.4f, 0.66f, 0.22f);
                int n = (int)((depth - 0.75f) / 0.135f);
                for (int i = 0; i < n; i++) Shell(r, false, 0.35f + i * 0.135f, 0.12f, 0.052f, 0.12f, 0.6f, COPPER);
                foreach (float v in new[] { 0.2f, 0.34f }) r.Pad(0.25f, v, depth - 0.4f, v + 0.05f, 0.18f);
                s.Face("-x", "drive motor and its gear");
                var l = s.On("-x").Cut(0.4f, 0.06f, depth - 0.25f, 0.66f, 0.22f);
                l.Finned(true, 0.36f, 0.22f, 0.16f, 0.195f, 0.5f, 1.05f, 6, 0.045f).Rod(true, 0.36f, 0.22f, 0.07f, 1.05f, 1.2f, LT).Gear(1.42f, 0.36f, 0.2f, 0.05f, 16, 0.12f).Disc(1.42f, 0.36f, 0.08f, 0.17f, LT);
                s.Face("-z", "gear turning six barrels");
                var b = s.On("-z").Hole(m, h, 0.37f, 0.26f);
                s.Moving = PartMotion.Spin(s.Point(s.W / 2, Rail + h, 0), s.Axis(2), 14f); // with the barrels
                b.Gear(m, h, 0.27f, 0.05f, 20, 0.1f, 0, DK).Disc(m, h, 0.07f, 0.2f, MID);
                for (int i = 0; i < 6; i++) { float a = MathF.Tau * i / 6, u = m + 0.175f * MathF.Cos(a), v = h + 0.175f * MathF.Sin(a); b.Disc(u, v, 0.065f, 0.155f, MID).Disc(u, v, 0.03f, 0.2f, LT); }
                s.Moving = null;
                s.Face("+y", "feed cover, hinged");
                var t = s.On("+y").Cut(0.28f, 0.3f, 0.76f, depth - 0.35f, 0.08f);
                t.Pad(0.33f, 0.4f, 0.71f, depth - 0.45f, 0.035f, MID);
                foreach (float v in new[] { 0.55f, depth / 2 - 0.1f, depth - 0.7f }) t.Pad(0.28f, v, 0.42f, v + 0.14f, 0.062f);
                break;
            }
            case "cannon":
            {
                s.Face("+z", "one long barrel");
                s.Face("+x", "charge cells between coils");
                var r = s.On("+x").Cut(0.3f, 0.06f, depth - 0.42f, 0.68f, 0.22f);
                float p = (depth - 0.72f) / 4;
                for (int i = 0; i < 4; i++)
                {
                    float u = 0.3f + (i + 0.5f) * p;
                    r.Rod(false, u, 0.16f, 0.14f, 0.12f, 0.62f);
                    if (i > 0) r.Pad(0.3f + i * p - 0.06f, 0.06f, 0.3f + i * p + 0.06f, 0.68f, 0.19f, COPPER);
                }
                s.Face("-x", "the coils round its bore");
                s.On("-x").Cut(0.42f, 0.06f, depth - 0.3f, 0.68f, 0.24f).Finned(true, 0.37f, 0.24f, 0.11f, 0.21f, 0.42f, depth - 0.3f, 9, 0.16f, COPPER);
                s.Face("-z", "breech and its lever");
                var b = s.On("-z").Hole(m, h, 0.37f, 0.28f);
                b.Ring(m, h, 0.29f, 0.34f, 0.1f, MID).Spokes(m, h, 0.1f, 0.26f, 4, 0.17f, 0.2f, 0.13f, MathF.PI / 4).Disc(m, h, 0.15f, 0.19f, MID).Bar(m - 0.02f, h - 0.02f, m + 0.2f, h + 0.2f, 0.08f, 0.06f, 0.25f, LT);
                s.Face("+y", "cooling fins across");
                var t = s.On("+y").Cut(0.28f, 0.3f, 0.76f, depth - 0.35f, 0.08f);
                for (int i = 0; i < 14; i++) { float v = 0.36f + i * (depth - 0.82f) / 13; t.Pad(0.28f, v, 0.76f, v + 0.07f, 0.05f); }
                break;
            }
            case "rocket":
            {
                s.Face("+z", "four tubes");
                s.Face("+x", "two rockets, ready to load");
                var r = s.On("+x").Cut(1.5f, 0.06f, depth - 0.36f, 0.68f, 0.22f);
                foreach (float v in new[] { 0.22f, 0.52f })
                {
                    float e = depth - 0.44f;
                    r.Turned(true, v, 0.13f, MID, 16, (1.56f, 0.015f), (1.66f, 0.06f), (1.78f, 0.1f), (e - 0.1f, 0.1f), (e, 0.065f)).Rod(true, v, 0.13f, 0.112f, 1.95f, 2.02f, COPPER);
                    foreach (int k in new[] { -1, 1 }) r.Pad(e - 0.22f, v + k * 0.115f - 0.018f, e, v + k * 0.115f + 0.018f, 0.13f);
                }
                s.Face("-x", "loading doors, latched");
                var l = s.On("-x").Cut(0.36f, 0.06f, 1.5f, 0.68f, 0.1f);
                foreach (float u in new[] { 0.41f, 0.95f })
                {
                    l.Pad(u, 0.11f, u + 0.5f, 0.63f, 0.035f, MID).Pad(u + 0.17f, 0.34f, u + 0.33f, 0.4f, 0.08f, LT);
                    foreach (float v in new[] { 0.16f, 0.5f }) l.Pad(u < 0.5f ? 0.36f : u + 0.43f, v, u < 0.5f ? u + 0.07f : 1.5f, v + 0.08f, 0.065f);
                }
                s.Face("-z", "four blast nozzles");
                foreach (float u in new[] { 0.22f, 0.62f }) foreach (float v in new[] { 0.21f, 0.61f })
                    s.On("-z").Hole(u, v, 0.17f, 0.28f).Ring(u, v, 0.1f, 0.15f, 0.24f, MID).Ring(u, v, 0.045f, 0.08f, 0.1f);
                s.Face("+y", "lifting eyes, hatch");
                var t = s.On("+y").Cut(0.28f, 0.5f, 0.76f, depth - 0.5f, 0.08f);
                t.Stand(Octagon(0.33f, 0.75f, 0.71f, depth - 0.75f, 0.1f), MID, false, 0.04f);
                foreach (float v in new[] { 0.62f, depth - 0.62f }) t.Ring(0.52f, v, 0.035f, 0.085f, 0.062f, LT);
                break;
            }
            case "laser":
            {
                s.Face("+z", "ribbed emitter, its lens");
                s.Face("+x", "coolant tank");
                var r = s.On("+x").Cut(0.25f, 0.06f, depth - 0.42f, 0.68f, 0.24f);
                r.Tank(true, 0.27f, 0.2f, 0.17f, 0.34f, depth - 0.52f).Rod(true, 0.57f, 0.12f, 0.045f, 0.25f, depth - 0.42f, LT);
                foreach (float u in new[] { 0.65f, depth - 0.85f }) r.Rod(true, 0.27f, 0.2f, 0.185f, u, u + 0.07f, DK).Rod(false, u + 0.2f, 0.12f, 0.035f, 0.4f, 0.57f, LT);
                s.Face("-x", "flash lamps, one over another");
                var l = s.On("-x").Cut(0.42f, 0.06f, depth - 0.25f, 0.68f, 0.2f);
                foreach (float v in new[] { 0.16f, 0.37f, 0.58f }) { l.Rod(true, v, 0.11f, 0.05f, 0.5f, depth - 0.33f, LT); foreach (float u in new[] { 0.47f, depth - 0.43f }) l.Rod(true, v, 0.11f, 0.085f, u, u + 0.13f, DK); }
                s.Face("-z", "radiator, two couplings");
                var b = s.On("-z").Cut(0.08f, 0.08f, 0.76f, 0.74f, 0.26f);
                for (int i = 0; i < 9; i++) b.Pad(0.1f + i * 0.0725f, 0.08f, 0.14f + i * 0.0725f, 0.74f, 0.1f);
                foreach (float u in new[] { 0.25f, 0.59f }) b.Disc(u, h, 0.13f, 0.15f, MID).Ring(u, h, 0.05f, 0.1f, 0.23f, LT);
                s.Face("+y", "cooling fins lengthwise");
                var t = s.On("+y").Cut(0.28f, 0.3f, 0.76f, depth - 0.35f, 0.08f);
                for (int i = 0; i < 5; i++) t.Pad(0.305f + i * 0.093f, 0.3f, 0.355f + i * 0.093f, depth - 0.35f, 0.05f);
                break;
            }
            case "salvage":
            {
                s.Face("+z", "prongs, emitter");
                s.Face("+x", "mode lights, scrap screw");
                s.On("+x").Cut(0.25f, 0.05f, depth - 0.42f, 0.53f, 0.24f).Finned(true, 0.29f, 0.24f, 0.07f, 0.215f, 0.25f, depth - 0.42f, 7, 0.1f, MID, foot: 0.08f);
                s.Face("-x", "pump and its ribbed hose");
                var l = s.On("-x").Cut(0.42f, 0.06f, depth - 0.25f, 0.68f, 0.24f);
                l.Disc(0.8f, 0.36f, 0.26f, 0.1f, MID, 24).Disc(0.8f, 0.36f, 0.12f, 0.16f).Disc(0.8f, 0.36f, 0.05f, 0.21f, LT).Bolts(0.8f, 0.36f, 0.2f, 8, 0.03f, 0.135f).Finned(true, 0.2f, 0.16f, 0.09f, 0.125f, 1.0f, depth - 0.25f, 8, 0.05f, DK);
                s.Face("-z", "crusher's toothed rollers");
                var b = s.On("-z").Cut(0.08f, 0.06f, 0.76f, 0.76f, 0.26f);
                b.Finned(true, 0.25f, 0.2f, 0.085f, 0.18f, 0.08f, 0.76f, 3, 0.1f, MID, foot: 0.12f).Finned(true, 0.57f, 0.2f, 0.085f, 0.18f, 0.19f, 0.65f, 2, 0.1f, MID, foot: 0.12f);
                s.Face("+y", "its power cable, clipped");
                var t = s.On("+y").Cut(0.36f, 0.25f, 0.66f, depth - 0.35f, 0.09f);
                t.Rod(false, 0.51f, 0.075f, 0.055f, 0.25f, depth - 0.35f, DK);
                for (int i = 0; i < 4; i++) { float v = 0.4f + i * (depth - 1.15f) / 3; t.Pad(0.4f, v, 0.62f, v + 0.08f, 0.078f, LT); }
                break;
            }
        }
    }

    // ---- the turrets: the plate's underside (the traverse ring and what comes up through it), then the head's back and flanks

    static void Beneath(Sheet s, string gun, float W, float plate)
    {
        float c = W / 2, deep = plate - 0.05f;
        if (gun == "pd")
        {
            s.Face("-y", "traverse ring, slip rings");
            var p = s.On("-y").Hole(c, c, 0.8f, deep).Ring(c, c, 0.66f, 0.76f, 0.045f, MID).Bolts(c, c, 0.71f, 12, 0.03f, 0.07f);
            foreach (float r in new[] { 0.14f, 0.29f, 0.44f }) p.Ring(c, c, r, r + 0.07f, 0.06f, COPPER);
            p.Bar(c + 0.1f, c, c + 0.6f, c, 0.09f, 0.09f, 0.085f, LT);
            return;
        }
        float R0 = gun switch { "plasma" => 1.65f, "artillery" => 2.1f, _ => 1.25f };
        var b = s.On("-y").Hole(c, c, R0, deep);
        switch (gun)
        {
            case "minigun":
                s.Face("-y", "toothed ring, belt's way up");
                b.Ring(c, c, R0 - 0.14f, R0 - 0.04f, 0.1f, MID).Spokes(c, c, R0 - 0.24f, R0 - 0.12f, 36, 0.09f, 0.1f, 0.08f);
                b.Pad(c - 0.62f, c - 0.36f, c + 0.62f, c + 0.36f, 0.03f);
                for (int i = 0; i < 8; i++) Shell(b, false, c - 0.49f + i * 0.14f, 0.08f, 0.055f, c - 0.3f, c + 0.3f, COPPER);
                break;
            case "flak":
                s.Face("-y", "ring, shell hoist's wheel");
                b.Ring(c, c, R0 - 0.16f, R0 - 0.04f, 0.1f, MID).Bolts(c, c, R0 - 0.1f, 16, 0.04f, 0.125f).Disc(c, c, 0.8f, 0.04f).Disc(c, c, 0.14f, 0.11f, MID);
                for (int i = 0; i < 8; i++) { float a = MathF.Tau * (i + 0.5f) / 8, u = c + 0.55f * MathF.Cos(a), v = c + 0.55f * MathF.Sin(a); b.Disc(u, v, 0.16f, 0.085f, COPPER).Disc(u, v, 0.05f, 0.12f, LT); }
                break;
            case "rocket":
                s.Face("-y", "roller ring, four hoist tubes");
                b.Ring(c, c, R0 - 0.07f, R0 - 0.03f, 0.1f, MID);
                for (int i = 0; i < 20; i++) { float a = MathF.Tau * i / 20; b.Disc(c + (R0 - 0.2f) * MathF.Cos(a), c + (R0 - 0.2f) * MathF.Sin(a), 0.09f, 0.11f, LT); }
                b.Pad(c - 0.6f, c - 0.6f, c + 0.6f, c + 0.6f, 0.04f);
                foreach (float u in new[] { -0.29f, 0.29f }) foreach (float v in new[] { -0.29f, 0.29f }) b.Ring(c + u, c + v, 0.17f, 0.25f, 0.12f, MID).Disc(c + u, c + v, 0.1f, 0.075f, COPPER);
                break;
            case "salvage":
                s.Face("-y", "ring, scrap chute's grate");
                b.Ring(c, c, R0 - 0.16f, R0 - 0.04f, 0.1f, MID).Bolts(c, c, R0 - 0.1f, 8, 0.05f, 0.125f);
                foreach (float k in new[] { -0.75f, 0.67f }) b.Pad(c + k, c - 0.67f, c + k + 0.08f, c + 0.67f, 0.12f, MID).Pad(c - 0.67f, c + k, c + 0.67f, c + k + 0.08f, 0.12f, MID);
                for (int i = 0; i < 7; i++) b.Pad(c - 0.585f + i * 0.18f, c - 0.67f, c - 0.495f + i * 0.18f, c + 0.67f, 0.06f);
                for (int i = 0; i < 3; i++) b.Pad(c - 0.67f, c - 0.4f + i * 0.36f, c + 0.67f, c - 0.32f + i * 0.36f, 0.09f, MID);
                break;
            case "plasma":
                s.Face("-y", "ring, coolant unions, feed");
                b.Ring(c, c, R0 - 0.2f, R0 - 0.05f, 0.12f, MID).Bolts(c, c, R0 - 0.125f, 24, 0.04f, 0.15f);
                b.Disc(c, c, 0.5f, 0.06f).Ring(c, c, 0.3f, 0.42f, 0.13f, COPPER).Disc(c, c, 0.2f, 0.16f, COPPER);
                for (int i = 0; i < 6; i++) { float a = MathF.Tau * i / 6, x = MathF.Cos(a), y = MathF.Sin(a); b.Bar(c + 0.5f * x, c + 0.5f * y, c + 0.9f * x, c + 0.9f * y, 0.1f, 0.1f, 0.09f, LT).Disc(c + 1.03f * x, c + 1.03f * y, 0.2f, 0.08f, MID).Ring(c + 1.03f * x, c + 1.03f * y, 0.07f, 0.14f, 0.16f, LT); }
                break;
            default:
                s.Face("-y", "ring, two drive gears, hoist");
                b.Ring(c, c, R0 - 0.16f, R0 - 0.04f, 0.14f, MID).Spokes(c, c, R0 - 0.3f, R0 - 0.14f, 60, 0.09f, 0.1f, 0.11f);
                foreach (int k in new[] { -1, 1 }) b.Gear(c + k * 1.36f, c, 0.4f, 0.07f, 18, 0.16f, 0.1f).Disc(c + k * 1.36f, c, 0.16f, 0.21f, LT);
                b.Ring(c, c, 0.56f, 0.7f, 0.18f, MID).Disc(c, c, 0.48f, 0.1f, COPPER).Disc(c, c, 0.12f, 0.15f, LT).Bolts(c, c, 0.63f, 12, 0.045f, 0.21f);
                foreach (int k in new[] { -1, 1 }) foreach (int j in new[] { -1, 1 }) b.Disc(c + k * 0.8f, c + j * 1.2f, 0.26f, 0.08f).Disc(c + k * 0.8f, c + j * 1.2f, 0.15f, 0.2f, LT);
                break;
        }
    }

    /// <summary>The middle of a head's back, w wide and h high.</summary>
    static void Rear(Sheet s, string gun, float w, float h)
    {
        float m = w / 2;
        switch (gun)
        {
            case "minigun":
            {
                s.Face("-z", "ammunition drum");
                var b = s.On("-z").Hole(m, h / 2, 0.27f, 0.3f);
                b.Ring(m, h / 2, 0.2f, 0.24f, 0.2f, MID).Disc(m, h / 2, 0.06f, 0.24f, LT);
                for (int i = 0; i < 9; i++) { float a = MathF.Tau * i / 9; b.Disc(m + 0.14f * MathF.Cos(a), h / 2 + 0.14f * MathF.Sin(a), 0.04f, 0.15f, COPPER); }
                break;
            }
            case "flak":
            {
                s.Face("-z", "two clips of shells");
                var b = s.On("-z").Cut(0.05f, 0.05f, w - 0.05f, h - 0.05f, 0.36f);
                for (int i = 0; i < 4; i++) foreach (float u in new[] { 0.21f, w - 0.21f }) { float v = 0.14f + i * (h - 0.28f) / 3; b.Disc(u, v, 0.078f, 0.25f, COPPER).Disc(u, v, 0.028f, 0.29f, LT); }
                foreach (float u in new[] { 0.075f, m - 0.04f, w - 0.115f }) b.Pad(u, 0.05f, u + (u > 0.1f && u < m ? 0.08f : 0.04f), h - 0.05f, 0.32f);
                break;
            }
            case "pd":
                s.Face("-z", "radar dome over its vents");
                s.On("-z").Cut(0.05f, 0.06f, w - 0.05f, h - 0.06f, 0.14f).Louvre(true, 0.05f, 0.08f, w - 0.05f, h - 0.08f, 5);
                break;
            case "salvage":
                s.Face("-z", "scrap hose's coupling");
                s.On("-z").Hole(m, h / 2, 0.19f, 0.3f).Ring(m, h / 2, 0.08f, 0.17f, 0.2f, MID).Bolts(m, h / 2, 0.125f, 6, 0.028f, 0.245f);
                break;
            case "plasma":
            {
                s.Face("-z", "two coolant tanks");
                var b = s.On("-z").Cut(0.07f, 0.07f, w - 0.07f, h - 0.07f, 0.4f);
                foreach (float u in new[] { m - 0.21f, m + 0.21f })
                {
                    b.Tank(false, u, 0.24f, 0.18f, 0.13f, h - 0.26f).Rod(false, u, 0.24f, 0.05f, h - 0.3f, h - 0.14f, LT);
                    foreach (float v in new[] { 0.32f, h - 0.5f }) b.Rod(false, u, 0.24f, 0.2f, v, v + 0.07f, DK);
                }
                b.Rod(true, h - 0.15f, 0.24f, 0.05f, m - 0.26f, m + 0.26f, LT);
                break;
            }
            case "artillery":
            {
                s.Face("-z", "breech and its lever");
                var b = s.On("-z").Hole(m, h / 2, 0.4f, 0.5f);
                b.Ring(m, h / 2, 0.31f, 0.37f, 0.2f, MID).Spokes(m, h / 2, 0.1f, 0.28f, 3, 0.2f, 0.26f, 0.26f, MathF.PI / 6).Disc(m, h / 2, 0.17f, 0.34f, MID).Bar(m - 0.04f, h / 2 + 0.04f, m + 0.24f, h / 2 - 0.24f, 0.09f, 0.07f, 0.42f, LT);
                break;
            }
        }
    }

    /// <summary>A head's flank, len long and h high, t thick: right (+x, u from its front) or left (-x, u from its back), under its cyan stripe.</summary>
    static void Flank(Sheet s, string gun, bool right, float len, float h, float t)
    {
        string f = right ? "+x" : "-x";
        float top = h - 0.25f, deep = MathF.Min(0.3f, t - 0.09f), v = (0.05f + top) / 2, tall = top - 0.05f;
        switch (gun)
        {
            case "minigun" when right:
            {
                s.Face(f, "ammunition belt");
                var r = s.On(f).Cut(0.1f, 0.05f, len - 0.1f, top, deep);
                for (int i = 0; i < 9; i++) Shell(r, false, 0.17f + i * 0.12f, 0.08f, 0.045f, 0.08f, top - 0.03f, COPPER);
                r.Pad(0.1f, 0.16f, len - 0.1f, 0.2f, 0.13f);
                break;
            }
            case "minigun":
                s.Face(f, "drive motor and its gear");
                s.On(f).Cut(0.1f, 0.05f, len - 0.1f, top, deep).Finned(true, v, 0.15f, 0.1f, 0.135f, 0.16f, 0.62f, 5, 0.045f).Rod(true, v, 0.15f, 0.05f, 0.62f, 0.74f, LT).Gear(0.92f, v, 0.12f, 0.028f, 12, 0.08f).Disc(0.92f, v, 0.05f, 0.125f, LT);
                break;
            case "flak" when right:
            {
                s.Face(f, "shells, ready to load");
                var r = s.On(f).Cut(0.1f, 0.05f, len - 0.1f, top, deep);
                for (int i = 0; i < 3; i++) Shell(r, true, 0.05f + (i + 0.5f) * tall / 3, 0.1f, 0.075f, len - 0.2f, 0.22f, COPPER);
                foreach (float u in new[] { len * 0.5f, len * 0.75f }) r.Pad(u, 0.05f, u + 0.06f, top, deep - 0.013f);
                break;
            }
            case "flak":
            {
                s.Face(f, "recoil springs");
                var r = s.On(f).Cut(0.1f, 0.05f, len - 0.1f, top, deep);
                foreach (float y in new[] { 0.05f + tall * 0.27f, 0.05f + tall * 0.73f }) r.Finned(true, y, 0.12f, 0.06f, 0.1f, 0.3f, len - 0.35f, 8, 0.045f, LT).Rod(true, y, 0.12f, 0.105f, 0.13f, 0.3f, DK).Rod(true, y, 0.12f, 0.105f, len - 0.35f, len - 0.16f, DK);
                break;
            }
            case "pd" when right:
                s.Face(f, "drum magazine");
                s.On(f).Hole(len / 2, v, 0.165f, deep).Ring(len / 2, v, 0.1f, 0.135f, 0.11f, MID).Spokes(len / 2, v, 0.03f, 0.105f, 6, 0.03f, 0.03f, 0.06f).Disc(len / 2, v, 0.045f, 0.115f, LT);
                break;
            case "pd":
            {
                s.Face(f, "its data plugs");
                var r = s.On(f).Cut(0.1f, 0.05f, len - 0.1f, top, deep);
                for (int i = 0; i < 4; i++) foreach (float y in new[] { 0.05f + tall * 0.27f, 0.05f + tall * 0.73f }) r.Disc(0.1875f + i * 0.175f, y, 0.055f, 0.05f, MID).Disc(0.1875f + i * 0.175f, y, 0.028f, 0.1f, LT);
                break;
            }
            case "salvage" when right:
                s.Face(f, "mode lights, ribbed hose");
                s.On(f).Cut(0.9f, 0.05f, len - 0.08f, top, deep).Finned(false, (0.9f + len - 0.08f) / 2, 0.15f, 0.1f, 0.13f, 0.05f, top, 5, 0.04f, DK);
                break;
            case "salvage":
                s.Face(f, "scrap screw");
                s.On(f).Cut(0.1f, 0.05f, len - 0.1f, top, deep).Finned(true, v, 0.23f, 0.06f, MathF.Min(0.19f, tall * 0.45f), 0.1f, len - 0.1f, 7, 0.09f, MID, foot: 0.07f);
                break;
            case "plasma" when right:
                s.Face(f, "its charging coils");
                s.On(f).Cut(0.15f, 0.06f, len - 0.15f, top, deep).Finned(true, v, 0.3f, 0.13f, 0.275f, 0.15f, len - 0.15f, 9, 0.12f, COPPER);
                break;
            case "plasma":
                s.Face(f, "coolant pump and pipe");
                s.On(f).Cut(0.15f, 0.06f, len - 0.15f, top, deep).Disc(0.6f, v, 0.35f, 0.12f, MID).Disc(0.6f, v, 0.18f, 0.18f).Disc(0.6f, v, 0.07f, 0.25f, LT).Bolts(0.6f, v, 0.28f, 8, 0.04f, 0.16f)
                    .Finned(true, v + 0.2f, 0.14f, 0.1f, 0.125f, 0.85f, len - 0.15f, 5, 0.06f, LT).Rod(true, v - 0.2f, 0.14f, 0.1f, 0.85f, len - 0.15f, LT);
                break;
            case "artillery" when right:
            {
                s.Face(f, "shells, racked upright");
                var r = s.On(f).Cut(0.15f, 0.05f, len - 0.15f, top, deep);
                for (int i = 0; i < 7; i++) Shell(r, false, 0.32f + i * (len - 0.64f) / 6, 0.19f, 0.14f, 0.08f, top - 0.03f, COPPER);
                r.Pad(0.15f, 0.2f, len - 0.15f, 0.27f, 0.27f);
                break;
            }
            case "artillery":
                s.Face(f, "elevating gears, handwheel");
                s.On(f).Cut(0.15f, 0.05f, len - 0.15f, top, deep).Gear(1.75f, v, 0.2f, 0.05f, 16, 0.12f).Disc(1.75f, v, 0.08f, 0.2f, LT).Gear(1.4f, v, 0.1f, 0.04f, 9, 0.16f, 0.2f, DK).Rod(true, v, 0.2f, 0.06f, 0.95f, 1.29f, LT)
                    .Ring(0.62f, v, 0.2f, 0.26f, 0.22f, LT).Spokes(0.62f, v, 0.04f, 0.21f, 4, 0.05f, 0.05f, 0.19f).Disc(0.62f, v, 0.07f, 0.25f, MID);
                break;
        }
        if (right) s.Face("+y", gun switch { "pd" => "dome, its short gun", "minigun" => "six barrels in its slot", "flak" => "four barrels in its slot", "salvage" => "prongs in its slot", "plasma" => "ringed barrel in its slot", _ => "one barrel, its sleeve" });
        if (right) s.Face("+z", gun switch { "pd" => "one short barrel", "minigun" => "six barrels", "flak" => "four barrels", "salvage" => "prongs, emitter", "plasma" => "one fat barrel", _ => "one heavy barrel" });
    }

    /// <summary>The rocket turret's pod, just drawn: 0.9 wide, 0.7 high, 1.38 long, its tubes open 0.9 of it.</summary>
    static void Pod(Sheet s)
    {
        s.Face("+z", "four tubes"); s.Face("+y", "its pod on the yoke");
        s.Face("-z", "four blast nozzles");
        foreach (float u in new[] { 0.22f, 0.68f }) foreach (float v in new[] { 0.18f, 0.52f })
            s.On("-z").Hole(u, v, 0.15f, 0.25f).Ring(u, v, 0.085f, 0.13f, 0.21f, MID).Ring(u, v, 0.035f, 0.065f, 0.1f);
    }

    /// <summary>The outer face of one arm of the rocket turret's yoke, just drawn: 0.4 long and 0.7 high, 0.15 thick.</summary>
    static void Arm(Sheet s, bool right)
    {
        if (right)
        {
            s.Face("+x", "firing plugs, their cables");
            var r = s.On("+x").Cut(0.05f, 0.05f, 0.35f, 0.65f, 0.1f);
            foreach (float u in new[] { 0.13f, 0.27f }) r.Rod(false, u, 0.065f, 0.03f, 0.05f, 0.4f, LT).Disc(u, 0.43f, 0.05f, 0.05f, MID).Disc(u, 0.56f, 0.05f, 0.05f, MID).Disc(u, 0.56f, 0.024f, 0.085f, LT);
            return;
        }
        s.Face("-x", "tilting gear");
        s.On("-x").Cut(0.05f, 0.05f, 0.35f, 0.65f, 0.1f).Gear(0.2f, 0.46f, 0.1f, 0.025f, 14, 0.045f).Disc(0.2f, 0.46f, 0.045f, 0.085f, LT).Gear(0.2f, 0.265f, 0.045f, 0.025f, 7, 0.07f, 0.2f, DK).Rod(false, 0.2f, 0.06f, 0.028f, 0.05f, 0.2f, LT);
    }
}
