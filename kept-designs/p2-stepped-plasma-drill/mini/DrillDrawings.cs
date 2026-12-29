using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Slice.Arms;

namespace Slice.Tests;

/// <summary>Drawings only, for the owner to pick from: two designs for the mining drill (auger, rollers) and two for the plasma drill (wheel, step). What turns is drawn with <paramref name="spin"/> on it.</summary>
public static class DrillDrawings
{
    public static readonly string[] Designs = { "auger", "rollers", "wheel", "step" };

    public static GunMesher Draw(string design, bool near = true, float spin = 0f)
    {
        var g = new GunMesher(near);
        static GunStuff Metal(string b, string d, string e) => new(b, d) { Edge = e, Grain = 2.6f, Bump = 0.12f, Streak = 0.9f, Metal = 1f, Rough = 0.35f };
        static GunStuff Paint(string c, string d) => new(c, d) { Edge = new Color(c).Lightened(0.45f).ToHtml(false), Bump = 0.06f, Grain = 1.7f, Rough = 0.5f };
        bool plasma = design is "wheel" or "step";
        var (m0, m1) = plasma ? ("3f7fdc", "2a57a0") : ("5fae4c", "3f7d34");
        GunStuff main = Paint(m0, m1), round = main with { Edge = new Color(m0).Lightened(0.14f).ToHtml(false) }, second = Paint("d8cfb6", "b5aa8c"), secondRound = second with { Edge = "e2dbc8" },
            core = Metal("363c47", "20242c", "7f8a9a"), black = Metal("3b3d42", "202226", "8b9098"), trim = Metal("98a3b1", "66707d", "dfe7f0"), steel = Metal("8b939d", "565e68", "e6ecf2"), hard = Metal("5a6069", "33383f", "c9d1da"),
            copper = Metal("d98a4e", "9c5a2c", "ffc79a"), wire = Metal("cf8044", "8e4f22", "b56c36"), brass = Metal("c79a45", "82601f", "ffe3a0"),
            polymer = new("343a41", "24282e") { Edge = "5f6972", Bump = 0.08f, Grain = 5f, Rough = 0.8f }, rubber = new("2a2c30", "18191c") { Edge = "565a62", Bump = 0.08f },
            hole = new("0c0d0f", "070809") { Edge = "0c0d0f", Bump = 0f, Rough = 1f }, clay = new("ede8dc", "cfc8b8") { Edge = "ffffff", Bump = 0.03f, Rough = 0.25f },
            lamp = new("73b3ff", "73b3ff") { Edge = "ffffff", Lit = 1f, Bump = 0f }, // (the mode's colour, as every hand tool's lamps: blue to gather)
            glow = new("2ec4b6", "2ec4b6") { Edge = "ffffff", Lit = 1f, Bump = 0f };

        void Mid(GunStuff m, float w, float edge, params (float F, float Y)[] line) => g.Slab(m, line, -w / 2f, w / 2f, edge);
        static (float, float)[] Rect(float f0, float f1, float y0, float y1) => new[] { (f0, y0), (f1, y0), (f1, y1), (f0, y1) };
        void Box(GunStuff m, float f0, float f1, float y0, float y1, float w, float x = 0f, float edge = 0.025f) => g.Slab(m, Rect(f0, f1, y0, y1), x - w / 2f, x + w / 2f, edge);
        void Lathe(GunStuff m, float y, params (float R, float F)[] line) => g.Group(new(-90, 0, 0), () => g.Turned(m, line), new(0, y, 0));
        void Bolt(float x, float y, float f, Vector3 turn) => g.Group(turn, () => g.Turned(black, (0.045f, -0.02f), (0.045f, 0.04f), (0f, 0.04f)), new(x, y, -f));
        void Handle(GunStuff foot)
        {
            Mid(polymer, 0.38f, 0.05f, g.Soft(0.035f, (0.24f, 0.14f), (0.2f, -0.12f), (0.1f, -0.2f), (0.14f, -0.34f), (0.02f, -0.42f), (0.05f, -0.56f), (-0.07f, -0.64f), (-0.04f, -0.78f), (-0.1f, -0.98f), (-0.5f, -0.93f), (-0.3f, -0.3f), (-0.4f, 0f), (-0.36f, 0.14f)));
            Mid(foot, 0.44f, 0.05f, (-0.04f, -0.92f), (-0.06f, -1.1f), (-0.58f, -1.03f), (-0.54f, -0.86f));
            Mid(trim, 0.14f, 0f, (0.14f, 0.1f), (0.36f, 0.1f), (0.33f, -0.12f), (0.38f, -0.4f), (0.3f, -0.42f), (0.2f, -0.14f));
        }
        // A blade wound round the tool's line, from f0 to f1: its foot on the core, its lip out at a radius, both narrowing forward.
        void Screw(GunStuff m, float y, float f0, float f1, float turns, Func<float, (float In, float Out)> r, float thick, int each, float start = 0f)
        {
            int n = (int)(turns * each);
            Vector3 P(float t, float rad, float df) { float a = start + t * turns * MathF.Tau; return new(rad * MathF.Cos(a), y + rad * MathF.Sin(a), -(f0 + (f1 - f0) * t + df)); }
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n, b = (i + 1) / (float)n;
                var (ia, oa) = r(a); var (ib, ob) = r(b);
                Vector3 mid = P((a + b) / 2f, 1f, 0f) - new Vector3(0, y, 0) ; Vector3 outw = new Vector3(mid.X, mid.Y, 0f).Normalized();
                g.Side(m, P(a, ia, thick), P(b, ib, thick), P(b, ob, thick * 0.3f), P(a, oa, thick * 0.3f), (Vector3.Forward + outw * 0.5f).Normalized());
                g.Side(m, P(a, ia, -thick), P(b, ib, -thick), P(b, ob, -thick * 0.3f), P(a, oa, -thick * 0.3f), (Vector3.Back + outw * 0.5f).Normalized());
                g.Side(trim, P(a, oa, thick * 0.3f), P(b, ob, thick * 0.3f), P(b, ob, -thick * 0.3f), P(a, oa, -thick * 0.3f), outw);
            }
        }
        void Body(Action draw) => g.Group(Vector3.Zero, draw, new(0, 0, -0.25f));
        void Turning(float y, Action draw) => g.Group(new(0, 0, spin), () => g.Group(Vector3.Zero, draw, new(0, -y, 0)), new(0, y, 0));
        switch (design)
        {
            case "auger": // a gear head with its motor standing on it, leant back, and out front a long open screw
            {
                const float y = 0.5f;
                Handle(main);
                Body(() =>
                {
                    // The gear head: a deep, square-shouldered casing with a bolted cover each side.
                    Mid(main, 0.8f, 0.07f, g.Soft(0.12f, (-0.78f, 0.0f), (0.98f, 0.0f), (1.24f, 0.2f), (1.24f, 0.82f), (1.0f, 1.0f), (-0.5f, 0.92f), (-0.78f, 0.62f)));
                    foreach (float s in new[] { -1f, 1f }) g.Group(new(0, 0, s * -90), () =>
                    {
                        g.Turned(core, (0.36f, 0.36f), (0.36f, 0.43f), (0.31f, 0.46f), (0f, 0.46f));
                        g.Turned(trim, (0.13f, 0.45f), (0.13f, 0.51f), (0.09f, 0.53f), (0f, 0.53f));
                        for (int k = 0; k < 5; k++) { float a = k * 72 * MathF.PI / 180f; g.Group(Vector3.Zero, () => g.Turned(black, (0.04f, 0.44f), (0.04f, 0.49f), (0f, 0.49f)), new(0.25f * MathF.Cos(a), 0, 0.25f * MathF.Sin(a))); }
                    }, new(0, y, -0.62f));
                    // The motor on it, leant back: a ribbed can under a domed cap, its brushes' covers at the sides.
                    g.Group(new(28, 0, 0), () =>
                    {
                        g.Turned(core, (0.34f, -0.2f), (0.34f, 0.12f));
                        g.Turned(second, (0.36f, 0.08f), (0.42f, 0.1f), (0.42f, 0.16f), (0.36f, 0.18f));
                        g.Turned(core, (0.36f, 0.16f), (0.4f, 0.22f), (0.35f, 0.27f), (0.4f, 0.32f), (0.35f, 0.37f), (0.4f, 0.42f), (0.36f, 0.47f));
                        g.Turned(main with { Edge = round.Edge }, (0.36f, 0.45f), (0.43f, 0.48f), (0.43f, 0.6f), (0.34f, 0.7f), (0f, 0.74f));
                    }, new(0, 0.9f, 0.02f));
                    // A lamp in its back, to the eye.
                    g.Group(new(47f, 0, 0), () => { g.Slab(black, Rect(-0.17f, 0.17f, -0.03f, 0.04f), -0.21f, 0.21f, 0.02f); g.Slab(lamp, Rect(-0.1f, 0.1f, 0.03f, 0.06f), -0.15f, 0.15f, 0f); }, new(0, 0.775f, 0.66f));
                    foreach (float s in new[] { -1f, 1f }) g.Tube(copper, 0.045f, (s * 0.24f, 0.98f, 0.1f), (s * 0.24f, 1.1f, 0.42f), (s * 0.22f, 1.06f, 0.95f), (s * 0.2f, 0.84f, 1.28f));
                    // The chuck.
                    Lathe(trim, y, (0.44f, 1.2f), (0.44f, 1.3f), (0.38f, 1.34f));
                    Turning(y, () =>
                    {
                        Lathe(core, y, (0.36f, 1.28f), (0.36f, 1.5f), (0.24f, 1.66f), (0.16f, 1.68f));
                        for (int k = 0; k < 3; k++) g.Group(new(0, 0, k * 120), () => Box(trim, 1.36f, 1.56f, 0.28f, 0.4f, 0.14f, 0f, 0.02f), new(0, y, 0));
                        // The screw, and the point it starts with.
                        Lathe(steel, y, (0.17f, 1.64f), (0.14f, 2.86f), (0f, 3.2f));
                        Screw(steel, y, 1.68f, 2.84f, 3f, t => (0.1f, 0.56f - 0.42f * t), 0.05f, near ? 14 : 8);
                    });
                });
                break;
            }
            case "rollers": // a squat ribbed gearbox, and three toothed cones on its nose that roll over each other
            {
                const float y = 0.5f;
                Handle(main);
                Body(() =>
                {
                    Mid(core, 0.5f, 0.05f, (-0.85f, 0.02f), (1.3f, 0.02f), (1.3f, 0.92f), (-0.85f, 0.92f));
                    // Two painted cheeks, and between them the gearbox's ribs.
                    foreach (float s in new[] { -1f, 1f }) g.Slab(main, g.Soft(0.1f, (-0.98f, 0.12f), (-0.7f, -0.04f), (1.16f, -0.04f), (1.34f, 0.16f), (1.34f, 0.84f), (1.1f, 1.04f), (0.3f, 1.04f), (-0.1f, 0.84f), (-0.98f, 0.84f)), s < 0 ? -0.44f : 0.24f, s < 0 ? -0.24f : 0.44f, 0.05f);
                    for (int i = 0; i < 5; i++) Box(trim, 0.34f + i * 0.17f, 0.42f + i * 0.17f, 0.86f, 1.0f, 0.46f, 0f, 0.015f);
                    Mid(black, 0.4f, 0.02f, (-0.96f, 0.2f), (-0.8f, 0.2f), (-0.8f, 0.78f), (-0.96f, 0.78f));
                    Box(lamp, -0.985f, -0.94f, 0.32f, 0.66f, 0.24f, 0f, 0f);
                    foreach (float s in new[] { -1f, 1f })
                    {
                        g.Group(new(0, 0, s * -90), () => { g.Turned(trim, (0.24f, 0.42f), (0.24f, 0.48f), (0.19f, 0.51f), (0f, 0.51f)); g.Turned(core, (0.1f, 0.5f), (0.1f, 0.55f), (0f, 0.55f)); }, new(0, y, -0.72f));
                        g.Tube(rubber, 0.06f, (s * 0.36f, 0.72f, 0.3f), (s * 0.52f, 0.76f, 0.5f), (s * 0.54f, 0.7f, 1.0f), (s * 0.36f, 0.62f, 1.42f));
                        foreach (var (bf, by) in new[] { (-0.8f, 0.7f), (0.14f, 0.12f), (1.12f, 0.88f), (1.12f, 0.12f) }) Bolt(s * 0.44f, by, bf, new(0, 0, s * -90));
                    }
                    Lathe(trim, y, (0.4f, 1.3f), (0.5f, 1.32f), (0.5f, 1.48f), (0.42f, 1.52f));
                    Turning(y, () =>
                    {
                        // The turning head: three legs, a toothed cone on each, leaning in to the middle.
                        Lathe(hard, y, (0.42f, 1.5f), (0.46f, 1.6f), (0.46f, 1.86f), (0.3f, 2.02f), (0f, 2.02f));
                        for (int k = 0; k < 3; k++) g.Group(new(0, 0, k * 120), () =>
                        {
                            g.Slab(hard, new[] { (1.7f, 0.18f), (2.3f, 0.24f), (2.62f, 0.36f), (2.56f, 0.56f), (2.2f, 0.58f), (1.7f, 0.5f) }, -0.17f, 0.17f, 0.04f);
                            // (The cone's axis: from the leg's end in and forward.)
                            g.Group(new(-138, 0, 0), () =>
                            {
                                g.Turned(steel, (0.24f, -0.06f), (0.31f, 0.0f), (0.3f, 0.12f), (0.22f, 0.26f), (0.1f, 0.4f), (0f, 0.42f));
                                foreach (var (r, h, n, tall) in new[] { (0.3f, 0.06f, 8, 0.12f), (0.21f, 0.24f, 4, 0.1f) })
                                    for (int t = 0; t < n; t++) g.Group(new(0, (t + k * 0.33f) * 360f / n + spin * 1.7f, 0), () => g.Slab(trim, new[] { (r - 0.05f, h - 0.055f), (r + tall, h - 0.012f), (r + tall, h + 0.012f), (r - 0.05f, h + 0.055f) }, -0.035f, 0.035f, 0f));
                            }, new(0, 0.42f, -2.56f));
                        }, new(0, y, 0));
                    });
                });
                break;
            }
            case "wheel": // a flaring shroud and a cutting wheel as wide as its mouth, burning in its slots
            {
                const float y = 0.5f;
                Handle(main);
                Body(() =>
                {
                    // The pack at its back: two cells side by side under a painted yoke.
                    Mid(core, 0.5f, 0.05f, (-0.8f, 0.0f), (1.2f, 0.0f), (1.2f, 0.5f), (-0.8f, 0.5f));
                    foreach (float s in new[] { -1f, 1f }) g.Group(new(-90, 0, 0), () =>
                    {
                        g.Turned(secondRound, (0f, -1.02f), (0.15f, -1.02f), (0.2f, -0.94f), (0.2f, 0.52f), (0.17f, 0.58f));
                        g.Turned(black, (0.19f, -0.5f), (0.225f, -0.48f), (0.225f, -0.34f), (0.19f, -0.32f));
                        g.Turned(lamp, (0f, -1.035f), (0.09f, -1.035f));
                    }, new(s * 0.21f, 0.62f, 0));
                    Mid(main, 0.9f, 0.06f, g.Soft(0.1f, (0.3f, 0.02f), (1.2f, 0.02f), (1.2f, 0.98f), (0.6f, 1.0f), (0.3f, 0.86f)));
                    Mid(main, 0.22f, 0.04f, (-0.7f, 0.74f), (0.4f, 0.74f), (0.5f, 0.96f), (-0.5f, 0.96f));
                    // The shroud, opening forward, with windings round its throat and six ribs outside.
                    Lathe(core, y, (0.36f, 1.18f), (0.36f, 1.66f));
                    for (int i = 0; i < 3; i++) { float f = 1.26f + i * 0.13f; Lathe(wire, y, (0.35f, f - 0.06f), (0.43f, f), (0.35f, f + 0.06f)); }
                    Lathe(round, y, (0.34f, 1.6f), (0.42f, 1.62f), (0.66f, 2.3f), (0.68f, 2.56f), (0.62f, 2.6f), (0.56f, 2.58f), (0.5f, 2.4f));
                    for (int k = 0; k < 6; k++) g.Group(new(0, 0, k * 60 + 30), () => g.Slab(second, new[] { (1.68f, 0.38f), (2.3f, 0.6f), (2.52f, 0.62f), (2.52f, 0.74f), (2.28f, 0.74f), (1.7f, 0.5f) }, -0.05f, 0.05f, 0.015f), new(0, y, 0));
                    Lathe(glow, y, (0.6f, 2.5f), (0f, 2.5f));
                    Lathe(glow, y, (0f, 2.52f), (0.55f, 2.52f));
                    Turning(y, () =>
                    {
                        // The wheel: a rim, six raked cutters from it to the hub, the fire showing between them, and a point in its middle.
                        Lathe(steel, y, (0.54f, 2.6f), (0.6f, 2.58f), (0.64f, 2.66f), (0.62f, 2.8f), (0.55f, 2.84f), (0.52f, 2.72f), (0.54f, 2.6f));
                        Lathe(hard, y, (0.2f, 2.54f), (0.22f, 2.82f), (0.16f, 2.92f), (0.09f, 2.96f), (0f, 3.2f));
                        for (int k = 0; k < 6; k++) g.Group(new(0, 0, k * 60), () =>
                        {
                            g.Group(new(0, 24, 0), () => g.Slab(hard, new[] { (-0.09f, 0.16f), (0.12f, 0.16f), (0.1f, 0.56f), (-0.09f, 0.56f) }, -0.07f, 0.07f, 0.02f), new(0, 0, -2.72f));
                            for (int t = 0; t < 3; t++) g.Slab(trim, new[] { (2.76f, 0.24f + t * 0.12f), (2.94f, 0.28f + t * 0.12f), (2.76f, 0.33f + t * 0.12f) }, -0.045f, 0.045f, 0f);
                            g.Group(new(0, 0, 30), () => g.Slab(trim, new[] { (2.64f, 0.58f), (2.86f, 0.62f), (2.9f, 0.7f), (2.68f, 0.7f) }, -0.06f, 0.06f, 0f));
                        }, new(0, y, 0));
                    });
                });
                break;
            }
            case "step": // a fork, and in it a stepped cone that burns in the grooves between its steps
            {
                const float y = 0.5f;
                Handle(main);
                Body(() =>
                {
                    // A deep back with a round window on the fire in it, and the fork that carries the cone.
                    Mid(core, 0.5f, 0.05f, (-0.7f, 0.02f), (1.0f, 0.02f), (1.0f, 0.9f), (-0.7f, 0.9f));
                    Mid(main, 0.72f, 0.07f, g.Soft(0.16f, (-0.96f, 0.2f), (-0.7f, -0.02f), (0.62f, -0.02f), (0.74f, 0.2f), (0.74f, 0.82f), (0.5f, 1.06f), (-0.62f, 1.06f), (-0.96f, 0.8f)));
                    Lathe(trim, y, (0.24f, -0.94f), (0.24f, -1.02f), (0.3f, -1.02f), (0.33f, -0.94f));
                    Lathe(lamp, y, (0f, -0.98f), (0.25f, -0.98f));
                    foreach (float s in new[] { -1f, 1f }) Bolt(s * 0.36f, 0.76f, -0.6f, new(0, 0, s * -90));
                    foreach (float s in new[] { -1f, 1f }) g.Group(new(0, 0, 90), () => g.Slab(second, new[] { (0.3f, -s * 0.3f), (0.96f, -s * 0.36f), (1.3f, -s * 0.6f), (2.08f, -s * 0.72f), (2.16f, -s * 0.82f), (1.24f, -s * 0.76f), (0.8f, -s * 0.5f), (0.3f, -s * 0.46f) }, y - 0.17f, y + 0.17f, 0.04f));
                    foreach (float s in new[] { -1f, 1f }) g.Group(new(0, 0, s * -90), () => g.Turned(trim, (0.12f, 0.73f), (0.12f, 0.84f), (0.08f, 0.88f), (0f, 0.88f)), new(0, y, -1.94f));
                    Lathe(core, y, (0.3f, 0.7f), (0.3f, 1.4f));
                    for (int i = 0; i < 3; i++) { float f = 1.07f + i * 0.13f; Lathe(wire, y, (0.29f, f - 0.06f), (0.36f, f), (0.29f, f + 0.06f)); }
                    Turning(y, () =>
                    {
                        // Its steps, the fire in the groove before each, and two cutting edges down it.
                        Lathe(hard, y, (0.3f, 1.36f), (0.56f, 1.5f), (0.62f, 1.58f), (0.62f, 1.84f), (0.58f, 1.88f), (0.44f, 1.88f));
                        Lathe(glow, y, (0.47f, 1.86f), (0.47f, 1.98f));
                        Lathe(steel, y, (0.4f, 1.96f), (0.5f, 1.96f), (0.52f, 2.0f), (0.52f, 2.18f), (0.48f, 2.22f), (0.34f, 2.22f));
                        Lathe(glow, y, (0.36f, 2.2f), (0.36f, 2.32f));
                        Lathe(hard, y, (0.3f, 2.3f), (0.38f, 2.3f), (0.4f, 2.34f), (0.4f, 2.5f), (0.36f, 2.54f), (0.22f, 2.54f));
                        Lathe(glow, y, (0.25f, 2.52f), (0.25f, 2.63f));
                        Lathe(steel, y, (0.2f, 2.61f), (0.26f, 2.61f), (0.28f, 2.65f), (0.27f, 2.8f), (0.2f, 2.86f), (0f, 3.2f));
                        for (int k = 0; k < 3; k++) g.Group(new(0, 0, k * 120), () =>
                        {
                            foreach (var (f, r) in new[] { (1.72f, 0.62f), (2.09f, 0.52f), (2.42f, 0.4f), (2.72f, 0.28f) })
                                g.Group(new(0, 0, -(f - 1.72f) * 60f), () => g.Slab(trim, new[] { (f - 0.17f, r - 0.05f), (f + 0.17f, r - 0.05f), (f + 0.19f, r + 0.07f), (f - 0.1f, r + 0.07f) }, -0.05f, 0.05f, 0f));
                        }, new(0, y, 0));
                    });
                });
                break;
            }
        }
        return g;
    }
}
