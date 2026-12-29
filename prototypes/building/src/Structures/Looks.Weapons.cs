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
    // form, no tiers. Every weapon seals only its mount face (its underside; the salvage laser not even that: Looks.Lasers.cs), so its body stands in from its other faces.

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

    /// <summary>A barrel along the bearing at (x, y), r round, from z0 to z1 where its muzzle piece (brake, flash hider) takes over, a cyan band at <paramref name="band"/>.</summary>
    static void Barrel(Sheet s, float x, float y, float r, float z0, float z1, float band)
    {
        s.Frustum(2, x, y, r, r, z0, z1, BORE, 14, runsOn: true);
        s.Frustum(2, x, y, r + 0.015f, r + 0.015f, band, band + 0.06f, CYN, 14, caps: false);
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

    // ==================================================================== what each side shows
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
    }

    /// <summary>The middle of a head's back, w wide and h high.</summary>
    static void Rear(Sheet s, string gun, float w, float h)
    {
        float m = w / 2;
        switch (gun)
        {
            case "pd":
                s.Face("-z", "radar dome over its vents");
                s.On("-z").Cut(0.05f, 0.06f, w - 0.05f, h - 0.06f, 0.14f).Louvre(true, 0.05f, 0.08f, w - 0.05f, h - 0.08f, 5);
                break;
        }
    }

    /// <summary>A head's flank, len long and h high, t thick: right (+x, u from its front) or left (-x, u from its back), under its cyan stripe.</summary>
    static void Flank(Sheet s, string gun, bool right, float len, float h, float t)
    {
        string f = right ? "+x" : "-x";
        float top = h - 0.25f, deep = MathF.Min(0.3f, t - 0.09f), v = (0.05f + top) / 2, tall = top - 0.05f;
        switch (gun)
        {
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
        }
        if (right) s.Face("+y", gun switch { "pd" => "dome, its short gun", "minigun" => "six barrels in its slot", "flak" => "four barrels in its slot", "salvage" => "prongs in its slot", "plasma" => "ringed barrel in its slot", _ => "one barrel, its sleeve" });
        if (right) s.Face("+z", gun switch { "pd" => "one short barrel", "minigun" => "six barrels", "flak" => "four barrels", "salvage" => "prongs, emitter", "plasma" => "one fat barrel", _ => "one heavy barrel" });
    }
}
