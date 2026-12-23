using System;
using System.Collections.Generic;
using System.Numerics;
using static GalHack.Deco.DecoSlot;

namespace GalHack.Deco;

/// <summary>
/// The cargo crate and the junction box, two looks of each (owner, 22 Dec: "Both can be used in different contexts."; the approved drawings,
/// F:\Galhack test\plain-looks\cargo-crate.png and junction-box.png). Each look is a piece of its own, so a place takes one or the other by
/// its set and its era in deco.json, and a player builds either.
/// </summary>
public static partial class DecoModels
{
    /// <summary>A box on one side of a square piece: a0 to a1 along the side, o0 to o1 out from the piece's middle.</summary>
    static DecoPart On(DecoBuilder b, char side, float a0, float a1, float y0, float y1, float o0, float o1, DecoSlot s) => side switch
    {
        'f' => b.Box(-a1, y0, -o1, -a0, y1, -o0, s),
        'b' => b.Box(a0, y0, o0, a1, y1, o1, s),
        'r' => b.Box(o0, y0, -a1, o1, y1, -a0, s),
        _ => b.Box(-o1, y0, a0, -o0, y1, a1, s),
    };

    /// <summary>The pallet both crates stand on: three deck boards on nine blocks on three runners.</summary>
    static void Pallet(DecoBuilder b)
    {
        foreach (float z in new[] { -0.4f, 0f, 0.4f })
        {
            b.Box(-0.48f, 0.065f, z - 0.075f, 0.48f, 0.09f, z + 0.075f, Wood);
            foreach (float x in new[] { -0.41f, 0f, 0.41f }) b.Box(x - 0.045f, 0.018f, z - 0.05f, x + 0.045f, 0.068f, z + 0.05f, Wood).Ghost();
        }
        foreach (float x in new[] { -0.41f, 0f, 0.41f }) b.Box(x - 0.05f, 0, -0.475f, x + 0.05f, 0.02f, 0.475f, Wood).Ghost();
    }

    /// <summary>Four points of a flat shape on a front face, carried from <paramref name="z"/> out to <paramref name="front"/>: bottom left and right, top left and right.</summary>
    static DecoPart Plate(DecoBuilder b, Vector2 bl, Vector2 br, Vector2 tl, Vector2 tr, float front, float z, DecoSlot s) => b.Hull(new[]
    {
        new Vector3(bl, front), new Vector3(br, front), new Vector3(tl, front), new Vector3(tr, front),
        new Vector3(bl, z), new Vector3(br, z), new Vector3(tl, z), new Vector3(tr, z),
    }, s);

    /// <summary>The live-wire sign, h high, on a face at z: a black edge, a yellow triangle and a bolt. Each part goes through <paramref name="on"/>.</summary>
    static void Live(DecoBuilder b, float x, float y, float z, float h, Func<DecoPart, DecoPart> on)
    {
        void Tri(float half, float lo, float hi, float proud, DecoSlot s) =>
            on(Plate(b, new(x - h * half, y + h * lo), new(x + h * half, y + h * lo), new(x - 0.002f, y + h * hi), new(x + 0.002f, y + h * hi), z - proud, z + 0.002f, s));
        Tri(0.6f, -0.5f, 0.55f, 0.003f, Dark);
        Tri(0.47f, -0.42f, 0.4f, 0.006f, Hazard);
        Vector2 P(float u, float v) => new(x + u * h, y + v * h);
        on(Plate(b, P(-0.13f, -0.08f), P(0.03f, -0.08f), P(-0.02f, 0.2f), P(0.06f, 0.2f), z - 0.0085f, z, Dark));
        on(Plate(b, P(-0.05f, -0.36f), P(-0.03f, -0.36f), P(-0.02f, -0.02f), P(0.13f, -0.02f), z - 0.0095f, z, Dark));
    }

    /// <summary>A pipe out of a box's top (up) or bottom, turned back into the wall, with a gland where it goes in.</summary>
    static void Conduit(DecoBuilder b, float x, float from, float to, float r, DecoSlot s)
    {
        const float z = 0.15f, wall = 0.25f;
        float up = to > from ? 1f : -1f;
        b.Tube(x, from - up * 0.004f, z, x, from + up * 0.018f, z, r + 0.022f, Chrome, 6).Ghost();
        b.Tube(x, from, z, x, from + up * 0.034f, z, r + 0.011f, Dark, 10).Ghost();
        b.Tube(x, from, z, x, to, z, r, s, 8).Ghost();
        b.Ball(x, to, z, r, s, 8).Ghost();
        b.Tube(x, to, z, x, to, wall, r, s, 8).Ghost();
    }

    static void Crates(Dictionary<string, Action<DecoBuilder>> r)
    {
        // A pressed steel shipping case: ribbed sides, cast corners, a label plate and two latches in front, a sunk handle at each end.
        r["cargo-crate"] = b =>
        {
            Pallet(b);
            b.Box(-0.425f, 0.088f, -0.425f, 0.425f, 0.88f, 0.425f, Body);
            foreach (float x in new[] { -1f, 1f })
                foreach (float z in new[] { -1f, 1f })
                {
                    b.Box(x * 0.39f, 0.092f, z * 0.39f, x * 0.468f, 0.862f, z * 0.468f, Body).Ghost();
                    foreach (float y in new[] { 0.09f, 0.755f }) b.Box(x * 0.36f, y, z * 0.36f, x * 0.478f, y + 0.1f, z * 0.478f, Dark).Ghost();
                    b.Box(x * 0.4f, 0.9f, z * 0.4f, x * 0.465f, 0.95f, z * 0.465f, Dark).Ghost().Loose();
                }
            foreach (char f in "fbrl")
            {
                On(b, f, -0.392f, 0.392f, 0.094f, 0.16f, 0.4f, 0.46f, Body).Ghost();
                On(b, f, -0.392f, 0.392f, 0.79f, 0.858f, 0.4f, 0.46f, Body).Ghost();
                int ribs = f switch { 'f' => 0, 'b' => 9, _ => 7 };
                for (int i = 0; i < ribs; i++)
                {
                    float a = -0.34f + 0.68f * i / (ribs - 1);
                    On(b, f, a - 0.022f, a + 0.022f, 0.158f, 0.792f, 0.42f, 0.45f, Body).Ghost();
                }
            }
            // The front: a framed panel, its blank label plate and four bars, and the latches that hold the lid.
            On(b, 'f', -0.36f, 0.36f, 0.19f, 0.6f, 0.42f, 0.443f, Body).Ghost();
            On(b, 'f', -0.32f, 0.32f, 0.23f, 0.56f, 0.44f, 0.449f, Body).Ghost();
            On(b, 'f', -0.3f, -0.06f, 0.36f, 0.52f, 0.445f, 0.4535f, Paper).Ghost();
            for (int i = 0; i < 4; i++) On(b, 'f', 0.08f, 0.27f, 0.3f + 0.055f * i, 0.328f + 0.055f * i, 0.445f, 0.4535f, i > 0 ? Trim : Dark).Ghost();
            foreach (float a in new[] { -0.24f, 0.24f })
            {
                On(b, 'f', a - 0.045f, a + 0.045f, 0.66f, 0.89f, 0.42f, 0.4745f, Dark).Ghost();
                On(b, 'f', a - 0.028f, a + 0.028f, 0.69f, 0.8f, 0.46f, 0.481f, Chrome).Ghost();
            }
            foreach (char f in "rl")
            {
                On(b, f, -0.15f, 0.15f, 0.52f, 0.68f, 0.42f, 0.4555f, Dark).Ghost();
                On(b, f, -0.1f, 0.1f, 0.585f, 0.615f, 0.45f, 0.475f, Chrome).Ghost();
            }
            // Hazard stripes along the front's foot.
            On(b, 'f', -0.35f, 0.35f, 0.1f, 0.152f, 0.455f, 0.463f, Hazard).Ghost();
            for (int i = 0; i < 7; i++)
            {
                float x = -0.34f + i * 0.0975f;
                Plate(b, new(x, 0.1f), new(x + 0.048f, 0.1f), new(x + 0.05f, 0.152f), new(x + 0.098f, 0.152f), -0.4645f, -0.457f, Dark).Ghost();
            }
            b.Box(-0.471f, 0.866f, -0.471f, 0.471f, 0.916f, 0.471f, Body).Loose();
            foreach (float x in new[] { -0.33f, -0.11f, 0.11f, 0.33f }) b.Box(x - 0.05f, 0.91f, -0.385f, x + 0.05f, 0.938f, 0.385f, Body).Ghost().Loose();
        };

        // A timber crate: planks with gaps between, corner battens, a cross brace, two steel straps and corner irons.
        r["timber-crate"] = b =>
        {
            Pallet(b);
            b.Box(-0.43f, 0.088f, -0.43f, 0.43f, 0.884f, 0.43f, Soil);
            foreach (char f in "fbrl")
            {
                float w = f is 'f' or 'b' ? 0.446f : 0.429f;
                for (int i = 0; i < 6; i++) On(b, f, -w, w, 0.094f + i * 0.131f, 0.217f + i * 0.131f, 0.42f, 0.446f, Wood).Ghost();
                foreach (float a in new[] { -0.395f, 0.395f })
                {
                    On(b, f, a - 0.05f, a + 0.05f, 0.096f, 0.88f, 0.44f, 0.466f, Wood).Ghost();
                    foreach (float y in new[] { 0.205f, 0.4f, 0.6f, 0.77f }) On(b, f, a - 0.008f, a + 0.008f, y, y + 0.016f, 0.46f, 0.4695f, Metal).Ghost();
                }
                On(b, f, -0.347f, 0.347f, 0.098f, 0.17f, 0.44f, 0.463f, Wood).Ghost();
                On(b, f, -0.347f, 0.347f, 0.8f, 0.878f, 0.44f, 0.463f, Wood).Ghost();
                if (f is 'f' or 'b')
                {
                    // The brace leans the same way seen from either side, so one never mirrors the other.
                    float z = f == 'f' ? -1f : 1f;
                    Vector3 At(float x, float y, float o) => new(x * -z, y, o * z);
                    b.Beam(At(-0.32f, 0.215f, 0.4505f), At(0.32f, 0.755f, 0.4505f), 0.1f, 0.02f, Wood).Ghost();
                }
                else
                {
                    On(b, f, -0.13f, 0.13f, 0.6f, 0.66f, 0.44f, 0.475f, Wood).Ghost();
                    foreach (float a in new[] { -0.1f, 0.1f }) On(b, f, a - 0.012f, a + 0.012f, 0.618f, 0.642f, 0.47f, 0.4785f, Metal).Ghost();
                }
            }
            for (int i = 0; i < 6; i++) b.Box(-0.467f + i * 0.156f, 0.882f, -0.465f, -0.313f + i * 0.156f - 0.005f, 0.915f, 0.465f, Wood).Loose();
            foreach (float z in new[] { -0.3f, 0.3f }) b.Box(-0.462f, 0.91f, z - 0.045f, 0.462f, 0.94f, z + 0.045f, Wood).Ghost().Loose();
            foreach (float z in new[] { -0.14f, 0.14f })
            {
                foreach (float x in new[] { -1f, 1f }) b.Box(x * 0.44f, 0.09f, z - 0.018f, x * 0.4725f, 0.92f, z + 0.018f, Dark).Ghost();
                b.Box(-0.4715f, 0.91f, z - 0.0175f, 0.4715f, 0.9195f, z + 0.0175f, Dark).Ghost().Loose();
                b.Box(0.05f, 0.912f, z - 0.026f, 0.13f, 0.932f, z + 0.026f, Chrome).Ghost().Loose();
            }
            foreach (float x in new[] { -1f, 1f })
                foreach (float z in new[] { -1f, 1f })
                    foreach (float y in new[] { 0.0925f, 0.843f }) b.Box(x * 0.4f, y, z * 0.4f, x * 0.476f, y + 0.066f, z * 0.476f, Metal).Ghost();
        };

        // A cast weatherproof cabinet: a louvred door on hinges with turn latches, cooling fins on one side, vents on the other.
        r["junction-box"] = b =>
        {
            b.Box(-0.2f, 0.1f, 0.066f, 0.2f, 0.8f, 0.25f, Metal);
            b.Box(-0.188f, 0.112f, 0.056f, 0.188f, 0.788f, 0.07f, Dark).Ghost();
            DecoPart Door(DecoPart p) => p.Loose().Door(-0.191f, 0.045f, 100);
            DecoPart Fitted(DecoPart p) => Door(p).Ghost();
            Door(b.Box(-0.198f, 0.105f, 0.022f, 0.198f, 0.795f, 0.054f, Body));
            Fitted(b.Box(-0.165f, 0.14f, 0.016f, 0.158f, 0.76f, 0.026f, Body));
            for (int i = 0; i < 4; i++) Fitted(b.Box(-0.15f, 0.16f + i * 0.034f, 0.009f, 0.142f, 0.178f + i * 0.034f, 0.02f, Dark));
            Live(b, -0.02f, 0.6f, 0.016f, 0.17f, Fitted);
            Fitted(b.Box(-0.105f, 0.33f, 0.011f, 0.115f, 0.45f, 0.02f, Dark));
            for (int i = 0; i < 4; i++)
            {
                DecoPart lamp = Fitted(b.Box(-0.088f + i * 0.049f, 0.355f, 0.007f, -0.048f + i * 0.049f, 0.425f, 0.014f, i < 3 ? Signal : Alert));
                if (i < 3) lamp.Lit();
            }
            foreach (float y in new[] { 0.24f, 0.66f })
            {
                Fitted(b.Tube(-0.191f, y - 0.045f, 0.03f, -0.191f, y + 0.045f, 0.03f, 0.0125f, Chrome, 8));
                Fitted(b.Tube(0.176f, y, 0.026f, 0.176f, y, 0.006f, 0.017f, Chrome, 10));
                Fitted(b.Box(0.171f, y - 0.014f, -0.002f, 0.181f, y + 0.014f, 0.01f, Alert));
            }
            for (int i = 0; i < 7; i++) b.Box(0.19f, 0.17f, 0.09f + i * 0.022f, 0.217f, 0.73f, 0.098f + i * 0.022f, Metal).Ghost();
            b.Box(-0.216f, 0.3f, 0.1f, -0.19f, 0.6f, 0.22f, Dark).Ghost();
            for (int i = 0; i < 6; i++) b.Box(-0.222f, 0.325f + i * 0.045f, 0.112f, -0.21f, 0.343f + i * 0.045f, 0.208f, Metal).Ghost();
            Conduit(b, -0.11f, 0.8f, 0.91f, 0.03f, Dark);
            Conduit(b, -0.01f, 0.8f, 0.87f, 0.02f, Bronze);
            Conduit(b, 0.09f, 0.8f, 0.885f, 0.025f, Dark);
            Conduit(b, 0f, 0.1f, 0.035f, 0.03f, Dark);
            foreach (float x in new[] { -0.215f, 0.215f }) foreach (float y in new[] { 0.16f - 0.03f, 0.735f }) b.Box(x - 0.02f, y, 0.23f, x + 0.02f, y + 0.035f, 0.249f, Chrome).Ghost();
            b.Spark(0, 0.45f, 0.0f);
            b.Light(0.0f, 0.39f, -0.2f, Signal);
        };

        // The same box with its works on show: two rows of breakers behind bars, copper strips and coloured leads, the main switch below.
        r["breaker-panel"] = b =>
        {
            b.Box(-0.195f, 0.105f, 0.19f, 0.195f, 0.795f, 0.25f, Dark);
            b.Box(-0.2f, 0.1f, 0.03f, 0.2f, 0.14f, 0.249f, Metal);
            b.Box(-0.2f, 0.76f, 0.03f, 0.2f, 0.8f, 0.249f, Metal);
            foreach (float x in new[] { -0.198f, 0.16f }) b.Box(x, 0.138f, 0.032f, x + 0.038f, 0.762f, 0.248f, Metal);
            b.Box(-0.165f, 0.13f, 0.036f, 0.165f, 0.36f, 0.06f, Body).Loose();
            b.Box(-0.164f, 0.352f, 0.04f, 0.164f, 0.374f, 0.2f, Metal).Ghost();
            Live(b, -0.055f, 0.24f, 0.036f, 0.15f, p => p.Ghost().Loose());
            b.Tube(0.1f, 0.24f, 0.04f, 0.1f, 0.24f, 0.014f, 0.034f, Dark, 12).Ghost().Loose();
            b.Box(0.092f, 0.21f, 0.004f, 0.108f, 0.27f, 0.018f, Alert).Ghost().Loose();
            for (int j = 0; j < 2; j++)
            {
                float y = 0.47f + 0.15f * j;
                b.Box(-0.15f, y - 0.012f, 0.176f, 0.15f, y + 0.012f, 0.194f, Chrome).Ghost();
                for (int i = 0; i < 6; i++)
                {
                    float x = -0.1275f + i * 0.051f;
                    bool on = (i + j * 5) % 7 != 3; // one of each row has tripped
                    b.Box(x - 0.021f, y - 0.045f, 0.125f, x + 0.021f, y + 0.045f, 0.182f, Plastic).Ghost().Loose();
                    b.Box(x - 0.008f, on ? y : y - 0.026f, 0.108f, x + 0.008f, on ? y + 0.026f : y, 0.127f, Dark).Ghost().Loose();
                    DecoPart lamp = b.Box(x - 0.007f, y - 0.04f, 0.121f, x + 0.007f, y - 0.03f, 0.127f, on ? Signal : Alert).Ghost().Loose();
                    if (on) lamp.Lit();
                }
            }
            foreach (float x in new[] { -0.158f, 0.158f }) b.Box(x - 0.0055f, 0.38f, 0.183f, x + 0.0055f, 0.735f, 0.192f, Bronze).Ghost();
            b.Box(-0.157f, 0.715f, 0.181f, 0.157f, 0.733f, 0.1915f, Bronze).Ghost();
            (float X, DecoSlot S)[] leads = { (-0.1275f, Alert), (-0.0765f, Fabric), (-0.0255f, Hazard) };
            foreach (var (x, s) in leads)
            {
                b.Tube(x + 0.012f, 0.765f, 0.15f, x + 0.012f, 0.71f, 0.13f, 0.008f, s, 6).Ghost().As(DecoFinish.Plastic);
                b.Tube(x + 0.012f, 0.712f, 0.131f, x, 0.66f, 0.15f, 0.008f, s, 6).Ghost().As(DecoFinish.Plastic);
            }
            foreach (float x in new[] { -0.155f, 0.155f }) b.Box(x - 0.008f, 0.37f, 0.034f, x + 0.008f, 0.764f, 0.046f, Chrome).Ghost();
            foreach (float y in new[] { 0.383f, 0.547f, 0.75f }) b.Box(-0.156f, y - 0.006f, 0.035f, 0.156f, y + 0.006f, 0.045f, Chrome).Ghost();
            for (int i = 0; i < 5; i++) b.Box(0.19f, 0.18f + i * 0.05f, 0.09f, 0.214f, 0.205f + i * 0.05f, 0.22f, Metal).Ghost();
            b.Tube(-0.19f, 0.3f, 0.15f, -0.224f, 0.3f, 0.15f, 0.05f, Chrome, 12).Ghost();
            b.Tube(-0.19f, 0.3f, 0.15f, -0.231f, 0.3f, 0.15f, 0.036f, Dark, 12).Ghost();
            b.Box(-0.215f, 0.45f, 0.11f, -0.19f, 0.72f, 0.21f, Metal).Ghost();
            Conduit(b, -0.11f, 0.8f, 0.91f, 0.03f, Dark);
            Conduit(b, 0f, 0.8f, 0.87f, 0.022f, Bronze);
            Conduit(b, 0.1f, 0.8f, 0.885f, 0.025f, Dark);
            Conduit(b, 0f, 0.1f, 0.035f, 0.03f, Dark);
            b.Spark(0, 0.55f, 0.1f);
            b.Light(0.0f, 0.55f, -0.1f, Signal);
        };
    }
}
