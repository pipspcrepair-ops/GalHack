using System;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// What is fixed flat on a wall, floor or roof: solar panels, one look per tier (owner, 17 Dec), each in true metres; the lights and the
/// ladder. Each is told from any side that shows more than its edge (<see cref="Sheet.Face"/>); T2's panel and light A's back as on the owner's approved sheets.
/// </summary>
public static partial class Looks
{
    // ==================================================================== solar panels
    const float PanelBase = 0.075f, PanelTop = 0.12f;
    const uint SolarCell = 0x1d2e4d, Bus = 0x4e6fa3;

    /// <summary>A panel's frame, its amber front edge, its back edge's <paramref name="plugs"/>, and the recess under it for what holds it up.</summary>
    static Sheet.Rec Panel(Sheet s, float W, float D, string cells, string under, int plugs)
    {
        s.Box(0, 0, D - 0.04f, W, PanelBase, D, AMB); s.On("+z", "its amber edge");
        s.Box(0, 0, 0, W, PanelBase, D - 0.04f, MID);
        s.On("+y", cells);
        foreach (string f in new[] { "-x", "+x" }) s.On(f, "edge on");
        var back = s.On("-z", "edge on, " + (plugs == 1 ? "a cable plug" : $"{plugs} cable plugs"));
        for (int i = 0; i < plugs; i++)
        {
            float u = W / 2 + (i - (plugs - 1) / 2f) * 0.5f;
            back.Cut(u - 0.12f, 0.02f, u + 0.12f, 0.055f, 0.05f, DP);
        }
        return s.On("-y", under).Cut(0.08f, 0.08f, W - 0.08f, D - 0.08f, 0.05f);
    }

    /// <summary>T1: six big tiles, on a spine and two ribs.</summary>
    static void SolarB(Sheet s, float W, float H, float D)
    {
        Panel(s, W, D, "six big tiles", "a spine, two ribs, a junction box", 1).Pad(W / 2 - 0.09f, 0.08f, W / 2 + 0.09f, D - 0.08f, 0.04f, MID)
            .Pad(0.08f, 0.9f, W - 0.08f, 1.02f, 0.032f, LT).Pad(0.08f, 1.98f, W - 0.08f, 2.1f, 0.032f, LT).Pad(0.5f, 0.22f, W / 2 - 0.09f, 0.58f, 0.036f);
        for (int i = 0; i < 2; i++)
            for (int j = 0; j < 3; j++)
            {
                s.Box(0.05f + i * 0.97f, PanelBase, 0.05f + j * 0.97f, 0.98f + i * 0.97f, PanelTop, 0.98f + j * 0.97f, 0x203a66);
                foreach (float u in new[] { 0.3f, 0.61f }) s.Rect("+y", u, 0.03f, u + 0.02f, 0.9f, Bus);
            }
    }

    /// <summary>T2: octagonal cells, set in a raised frame, on four purlins.</summary>
    static void SolarA(Sheet s, float W, float H, float D)
    {
        Panel(s, W, D, "octagonal cells, set in the frame", "four purlins, a junction box, its cable", 2)
            .Pad(0.6f, 0.08f, 0.74f, D - 0.08f, 0.03f, MID).Pad(W - 0.74f, 0.08f, W - 0.6f, D - 0.08f, 0.03f, MID).Pad(0.08f, 0.72f, W - 0.08f, 0.84f, 0.038f, LT).Pad(0.08f, 2.16f, W - 0.08f, 2.28f, 0.038f, LT)
            .Pad(W / 2 - 0.25f, 1.3f, W / 2 + 0.25f, 1.7f, 0.034f).Rod(true, 1.5f, 0.032f, 0.02f, W / 2 + 0.25f, W - 0.74f, MID);
        const float rim = 0.07f, between = 0.06f;
        s.Box(0, PanelBase, D - rim, W, PanelTop, D, AMB); s.Box(0, PanelBase, 0, W, PanelTop, rim, MID);
        foreach (float x in new[] { 0, W - rim }) s.Box(x, PanelBase, rim, x + rim, PanelTop, D - rim, MID);
        const int across = 6, along = 5;
        float du = (W - 2 * rim - between) / across, dv = (D - 2 * rim - between) / along;
        s.Fine = true;
        for (int i = 0; i < across; i++)
            for (int j = 0; j < along; j++)
                s.Hull(SolarCell, Octagon(rim + between + i * du, rim + between + j * dv, rim + (i + 1) * du, rim + (j + 1) * dv, 0.09f)
                    .SelectMany(q => new[] { PanelBase, PanelTop - 0.015f }.Select(y => new Vector3(q.U, y, q.V))).ToArray());
        s.Fine = false;
    }

    /// <summary>T3: four long strips, on a braced lattice with a junction box to each strip and one main cable.</summary>
    static void SolarC(Sheet s, float W, float H, float D)
    {
        Sheet.Rec under = Panel(s, W, D, "four long strips", "a braced lattice, four junction boxes, a main", 4);
        for (int j = 0; j < 4; j++)
        {
            float v = 0.15f + j * 1.9f;
            under.Pad(0.08f, v - 0.07f, W - 0.08f, v + 0.07f, 0.038f, LT);
            if (j < 3) under.Bar(0.27f, v + 0.07f, W - 0.27f, v + 1.83f, 0.1f, 0.1f, 0.022f, MID).Bar(0.27f, v + 1.83f, W - 0.27f, v + 0.07f, 0.1f, 0.1f, 0.016f, MID);
        }
        foreach (float u in new[] { 0.2f, W - 0.2f }) under.Pad(u - 0.07f, 0.08f, u + 0.07f, D - 0.08f, 0.03f, MID);
        for (int i = 0; i < 4; i++) under.Pad(0.35f + i * 0.95f, 2.85f, 0.8f + i * 0.95f, 3.15f, 0.042f);
        under.Rod(true, 3f, 0.032f, 0.02f, 0.27f, W - 0.27f, ORN);
        const float gap = 0.12f;
        float wide = (W - 5 * gap) / 4;
        for (int i = 0; i < 4; i++)
        {
            float x = gap + i * (wide + gap);
            s.Box(x, PanelBase, gap, x + wide, PanelTop, D - gap, SolarCell);
            for (int j = 1; j < 12; j++) s.Rect("+y", 0.03f, j * 0.48f - 0.012f, wide - 0.03f, j * 0.48f + 0.012f, Bus);
        }
    }

    // ==================================================================== lights: each stands on its back (the sheet's bottom)
    static void LightEdges(Sheet s)
    {
        foreach (string f in new[] { "+x", "-x", "+z", "-z" }) s.On(f, "edge on");
    }

    static void LightA(Sheet s, float W, float H, float D)
    {
        s.Box(0.15f, 0, 0.15f, 0.85f, 0.08f, 0.85f, DP); LightEdges(s); s.On("+y", "a flat square lamp");
        var back = s.On("-y", "lamp socket, cable way, four screw holes");
        back.Hole(0.35f, 0.35f, 0.2f, 0.055f).Ring(0.35f, 0.35f, 0.12f, 0.165f, 0.035f, MID).Disc(0.35f, 0.35f, 0.04f, 0.04f, LT);
        back.Cut(0.31f, 0.58f, 0.39f, 0.68f, 0.055f, DP);
        foreach (float u in new[] { 0.09f, 0.61f }) foreach (float v in new[] { 0.09f, 0.61f }) back.Hole(u, v, 0.035f, 0.055f, DP, 12);
        s.Box(0.25f, 0.08f, 0.25f, 0.75f, 0.12f, 0.75f, LAMP, true);
    }

    static void LightB(Sheet s, float W, float H, float D)
    {
        s.Box(0.3f, 0, 0.3f, 0.7f, 0.1f, 0.7f, DP); LightEdges(s); s.On("+y", "a round lamp");
        var back = s.On("-y", "a small round socket, two screw holes");
        back.Hole(0.2f, 0.2f, 0.1f, 0.06f).Ring(0.2f, 0.2f, 0.055f, 0.075f, 0.04f, MID).Disc(0.2f, 0.2f, 0.03f, 0.045f, LT);
        foreach (float at in new[] { 0.05f, 0.35f }) back.Hole(at, at, 0.025f, 0.06f, DP, 12);
        s.Frustum(1, 0.5f, 0.5f, 0.17f, 0.17f, 0.1f, 0.45f, LAMP, glow: true, glowCap: LAMP, keep: 0.1f);
    }

    // ==================================================================== ladder
    /// <summary>Two rails standing off the wall it hangs on, each held to it by two brackets on plates, and four rungs between them.</summary>
    static void Ladder(Sheet s, float W, float H, float D)
    {
        s.Face("+z", "two rails, four rungs"); s.Face("-z", "four brackets on their plates");
        foreach (string f in new[] { "+y", "-y" }) s.Face(f, "its rails' ends");
        foreach (string f in new[] { "-x", "+x" }) s.Face(f, "a rail, two brackets");
        foreach (float x in new[] { 0.12f, 0.8f })
        {
            s.Box(x, 0, 0.04f, x + 0.08f, 1, 0.12f, DK);
            foreach (float y in new[] { 0.08f, 0.85f })
            {
                s.Box(x - 0.02f, y - 0.03f, 0, x + 0.1f, y + 0.09f, 0.015f, MID);
                s.Box(x + 0.01f, y, 0.015f, x + 0.07f, y + 0.06f, 0.04f, DK);
            }
        }
        foreach (float y in new[] { 0.12f, 0.37f, 0.62f, 0.87f }) s.Box(0.2f, y, 0.05f, 0.8f, y + 0.05f, 0.11f, DK);
    }
}
