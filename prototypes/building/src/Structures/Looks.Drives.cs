using System;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// What the deconstructor's and the doors' other sides show (F8 "A component can be told from any side"; the owner's approved sheets,
/// F:\Galhack test\f8-device-sides): the works that drive the part seen from the front.
/// </summary>
public static partial class Looks
{
    // ==================================================================== The deconstructor: gears, chain, motor, hatch, grate
    static void DeconSides(Sheet s, bool jaws)
    {
        string works = jaws ? "jaws" : "drums";
        s.Face("+z", jaws ? "toothed jaws" : "toothed drums");

        s.Face("-z", "the gears that drive them").Cut(0.2f, 0.28f, 1.8f, 1.68f, 0.34f)
            .Gear(0.74f, 0.82f, 0.4f, 0.07f, 16, 0.2f, 0.71f, MID).Gear(1.27f, 1.28f, 0.24f, 0.07f, 10, 0.2f, 3.537f, LT)
            .Disc(0.74f, 0.82f, 0.22f, 0.25f).Disc(0.74f, 0.82f, 0.1f, 0.31f, LT, 6).Disc(1.27f, 1.28f, 0.1f, 0.28f, DK, 6);

        var chain = s.Face("-x", $"the chain to both {works}").Cut(0.45f, 0.35f, 1.85f, 1.7f, 0.2f);
        var wheels = new[] { (1.5f, 0.65f, 0.19f), (1.5f, 1.4f, 0.19f), (0.76f, 1.02f, 0.13f) };
        foreach (var (u, v, r) in wheels) chain.Gear(u, v, r, 0.04f, r > 0.15f ? 12 : 9, 0.14f).Disc(u, v, r > 0.15f ? 0.08f : 0.06f, 0.18f, DK, 6);
        chain.Belt(-0.012f, 0.06f, 0.1f, LT, wheels);

        var motor = s.Face("+x", "the motor, on its side").Cut(0.2f, 0.45f, 1.6f, 1.55f, 0.22f);
        motor.Finned(true, 1, 0.42f, 0.38f, 0.405f, 0.55f, 1.35f, 5, 0.05f)
            .Rod(true, 1, 0.22f, 0.1f, 0.4f, 0.55f, LT).Pad(0.26f, 0.72f, 0.42f, 1.28f, 0.17f).Rod(true, 1, 0.3f, 0.22f, 1.35f, 1.5f, DK);

        // Top: what bites, through its hatch, and the cover beside it.
        var top = s.Face("+y", jaws ? "the jaws, through their hatch" : "a drum, through its hatch");
        var hatch = top.Cut(0.3f, 0.22f, 1.7f, 0.98f, 0.28f);
        if (jaws)
        {
            foreach (bool far in new[] { false, true })
            {
                float root = far ? 0.8f : 0.4f, tip = far ? 0.5f : 0.7f, mid = (far ? -1 : 1) * 0.02f; // rooted in its bar
                hatch.Pad(0.3f, far ? 0.8f : 0.22f, 1.7f, far ? 0.98f : 0.4f, 0.22f);
                for (int i = 0; i < (far ? 4 : 5); i++)
                {
                    float u = (far ? 0.5875f : 0.45f) + i * 0.275f;
                    hatch.Gem(0xd5dae2, (u - 0.1f, root - mid, 0.1f), (u + 0.1f, root - mid, 0.1f), (u - 0.1f, root - mid, 0.26f), (u + 0.1f, root - mid, 0.26f), (u, tip, 0.17f));
                }
            }
        }
        else
        {
            hatch.Rod(true, 0.6f, 0.3f, 0.16f, 0.3f, 1.7f);
            for (int i = 0; i < 4; i++)
            {
                float u = 0.5f + i * 0.333f;
                hatch.Rod(true, 0.6f, 0.3f, 0.2f, u - 0.06f, u + 0.06f, LT)
                    .Gem(0xf2f4f7, (u - 0.05f, 0.55f, 0.11f), (u + 0.05f, 0.55f, 0.11f), (u + 0.05f, 0.65f, 0.11f), (u - 0.05f, 0.65f, 0.11f), (u, 0.6f, 0.015f));
                foreach (int k in new[] { -1, 1 })
                    hatch.Gem(0xf2f4f7, (u - 0.05f, 0.6f + k * 0.12f, 0.15f), (u + 0.05f, 0.6f + k * 0.12f, 0.15f), (u - 0.05f, 0.6f + k * 0.17f, 0.22f), (u + 0.05f, 0.6f + k * 0.17f, 0.22f), (u, 0.6f + k * 0.3f, 0.08f));
            }
        }
        top.Cut(0.3f, 1.14f, 1.7f, 1.6f, 0.07f).Pad(0.35f, 1.19f, 1.65f, 1.55f, 0.035f, MID).Pad(0.8f, 1.34f, 1.2f, 1.4f, 0.055f, LT);

        var grate = s.Face("-y", "the scrap grate").Cut(0.3f, 0.35f, 1.7f, 1.75f, 0.24f, DP);
        for (int i = -2; i <= 2; i++) // bars corner to corner, both ways
        {
            float c = i * 0.42f, half = 0.7f - MathF.Abs(c) / 2 - 0.036f, w = 0.1f;
            grate.Bar(1 + c / 2 - half, 1.05f - c / 2 - half, 1 + c / 2 + half, 1.05f - c / 2 + half, w, w, 0.16f)
                .Bar(1 + c / 2 - half, 1.05f + c / 2 + half, 1 + c / 2 + half, 1.05f + c / 2 - half, w, w, 0.21f, MID);
        }
    }

    // ==================================================================== Doors: the latch in each jamb, the closer in the head
    const uint SlotBack = 0x14171c;

    /// <summary>How deep the slot goes into a frame <paramref name="deep"/> thick: a third of it, 6 cm at most.</summary>
    static float SlotDepth(float deep) => MathF.Min(0.06f, deep / 3);

    /// <summary>
    /// The slot a door's half slides into, from end to end of the inside of its frame, two guide rails along it, short of its ends; <paramref name="deep"/>
    /// the true thickness of the frame there.
    /// </summary>
    static void LeafSlot(Sheet.Side frame, float from, float to, float depth, float deep, bool along = false)
    {
        float a = depth + 0.03f, b = 1 - a, cut = SlotDepth(deep), rail = (b - a) / 4;
        var slot = along ? frame.Cut(from, a, to, b, cut, SlotBack) : frame.Cut(a, from, b, to, cut, SlotBack);
        foreach (float m in new[] { a + rail, b - rail })
            if (along) slot.Pad(from + 0.03f, m - 0.02f, to - 0.03f, m + 0.02f, cut * 0.45f, MID); else slot.Pad(m - 0.02f, from + 0.03f, m + 0.02f, to - 0.03f, cut * 0.45f, MID);
    }

    /// <summary>A door's frame seen edge on, <paramref name="jamb"/> and <paramref name="head"/> true metres thick: its relief goes half way into them, since the leaf's slot (<see cref="LeafSlot"/>) comes the other way.</summary>
    static void DoorSides(Sheet s, float jamb, float head)
    {
        float W = s.TrueW, H = s.TrueH;
        s.Face("+z", "the leaf in its frame");
        s.Face("-z", "the leaf in its frame");
        int catches = (int)MathF.Round((H - 0.9f) / 1.1f) + 1;
        foreach (string f in new[] { "-x", "+x" })
        {
            var latch = s.Face(f, "the latch's rod, gear and catches").At(0, 0, 1, MathF.Min(1, jamb * 0.45f / 0.04f)).Cut(0.3f, 0.14f, 0.7f, H - 0.2f, 0.04f);
            latch.Pad(0.44f, 0.14f, 0.52f, H - 0.2f, 0.014f, MID); // the rod, a rack along it at hand height
            for (int i = 0; i < 7; i++) latch.Pad(0.52f, 0.755f + i * 0.066f, 0.55f, 0.788f + i * 0.066f, 0.012f, MID);
            latch.Gear(0.615f, 0.97f, 0.05f, 0.018f, 10, 0.02f, 0, LT);
            for (int i = 0; i < catches; i++)
            {
                float v = 0.3f + i * (H - 0.9f) / (catches - 1);
                latch.Pad(0.36f, v, 0.64f, v + 0.24f, 0.021f).Disc(0.5f, v + 0.12f, 0.07f, 0.027f, LT);
            }
        }
        // The closer lies flat in the head; on a wide door its track runs on across it.
        float from = MathF.Max(0.1f, jamb + 0.03f), q = (1 - 2 * from) / 0.8f, w = (W - 2 * from) / q + 0.1f;
        var closer = s.Face("+y", "the closer's motor and gear").At(from - 0.1f * q, 0.5f - 0.5f * q, q, head * 5f).Cut(0.1f, 0.28f, w, 0.72f, 0.1f);
        closer.Pad(0.14f, 0.36f, 0.52f, 0.64f, 0.045f, MID).Pad(0.14f, 0.43f, 0.52f, 0.57f, 0.065f, MID);
        foreach (float u in new[] { 0.22f, 0.38f }) closer.Pad(u, 0.33f, u + 0.05f, 0.67f, 0.08f);
        closer.Gear(0.71f, 0.5f, 0.12f, 0.03f, 12, 0.05f).Disc(0.71f, 0.5f, 0.05f, 0.075f, LT);
        if (w > 1.2f) closer.Pad(0.9f, 0.46f, w, 0.54f, 0.04f, MID);
        s.Face("-y", "the sill");
    }
}
