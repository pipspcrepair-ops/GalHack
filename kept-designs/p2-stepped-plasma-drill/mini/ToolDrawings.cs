using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Slice.Arms;

namespace Slice.Tests;

/// <summary>Drawings only, for the owner to pick from (branch proto/tool-options, never merged): three bodies for the Sleeper tool's family, in the guns' own frame and finish.</summary>
public static class ToolDrawings
{
    public static readonly string[] Designs = { "ring", "reel", "jaw" };
    public static readonly string[] Tools = { "sleeper-tool", "mining-drill", "plasma-drill", "plating-gun", "paint-gun" };

    /// <summary>A tool's paint: its shell, its shade, and the second shell beside it.</summary>
    static (string Main, string Shade, string Second, string SecondShade) Livery(string tool) => tool switch
    {
        "mining-drill" => ("5fae4c", "3f7d34", "d8cfb6", "b5aa8c"),
        "plasma-drill" => ("3f7fdc", "2a57a0", "d8cfb6", "b5aa8c"),
        "plating-gun" => ("159c90", "0d6b66", "d8cfb6", "b5aa8c"),
        "paint-gun" => ("e85d04", "b04403", "d8cfb6", "b5aa8c"),
        _ => ("dcd3ba", "bcb092", "8d8470", "6b6454"),
    };

    public static GunMesher Draw(string design, string tool, bool near = true)
    {
        var g = new GunMesher(near);
        static GunStuff Metal(string b, string d, string e) => new(b, d) { Edge = e, Grain = 2.6f, Bump = 0.12f, Streak = 0.9f, Metal = 1f, Rough = 0.35f };
        static GunStuff Lamp(string c) => new(c, c) { Edge = "ffffff", Lit = 1f, Bump = 0f };
        static GunStuff Paint(string c, string d) => new(c, d) { Edge = new Color(c).Lightened(0.45f).ToHtml(false), Bump = 0.06f, Grain = 1.7f, Rough = 0.5f };
        var (m0, m1, s0, s1) = Livery(tool);
        GunStuff main = Paint(m0, m1), round = Paint(m0, m1) with { Edge = new Color(m0).Lightened(0.14f).ToHtml(false) }, second = Paint(s0, s1), core = Metal("363c47", "20242c", "7f8a9a"), black = Metal("3b3d42", "202226", "8b9098"), trim = Metal("98a3b1", "66707d", "dfe7f0"),
            copper = Metal("d98a4e", "9c5a2c", "ffc79a"), brass = Metal("c79a45", "82601f", "ffe3a0"), polymer = new("343a41", "24282e") { Edge = "5f6972", Bump = 0.08f, Grain = 5f, Rough = 0.8f },
            wire = Metal("cf8044", "8e4f22", "b56c36"), rubber = new("2a2c30", "18191c") { Edge = "565a62", Bump = 0.08f }, hole = new("0c0d0f", "070809") { Edge = "0c0d0f", Bump = 0f, Rough = 1f }, clay = new("ede8dc", "cfc8b8") { Edge = "ffffff", Bump = 0.03f, Rough = 0.25f },
            glow = Lamp("2ec4b6"), bright = Lamp("a8fff4"), cell = new("1c7f78", "125a57") { Edge = "2ec4b6", Lit = 0.55f, Bump = 0f, Grain = 4f };

        void Mid(GunStuff m, float w, float edge, params (float F, float Y)[] line) => g.Slab(m, line, -w / 2f, w / 2f, edge);
        void Both(GunStuff m, float x0, float x1, float edge, params (float F, float Y)[] line)
        {
            g.Slab(m, line, x0, x1, edge);
            g.Slab(m, line, -x1, -x0, edge);
        }
        static (float, float)[] Rect(float f0, float f1, float y0, float y1) => new[] { (f0, y0), (f1, y0), (f1, y1), (f0, y1) };
        void Box(GunStuff m, float f0, float f1, float y0, float y1, float w, float x = 0f, float edge = 0.025f) => g.Slab(m, Rect(f0, f1, y0, y1), x - w / 2f, x + w / 2f, edge);
        void Lathe(GunStuff m, float y, float x, params (float R, float F)[] line) => g.Group(new(-90, 0, 0), () => g.Turned(m, line), new(x, y, 0));
        void Across(float f, float y, Action draw) => g.Group(new(0, 0, -90), draw, new(0, y, -f)); // the lathe's axis across the tool, its up to the right
        void Plan(GunStuff m, float y0, float y1, float edge, params (float F, float X)[] line) => g.Group(new(0, 0, 90), () => g.Slab(m, line.Select(p => (p.F, p.X)).ToArray(), y0, y1, edge)); // a plate of this outline seen from above
        void Hoop(GunStuff m, float y, float r, float w, float f, float x = 0f) => g.Ring(m, r, w, new(x, y, -f), new(90, 0, 0));
        void Pins(GunStuff m, float f, float y, float x, float r, float t = 0.04f)
        {
            foreach (float s in new[] { -1f, 1f }) g.Group(new(0, 0, s * -90), () => g.Turned(m, (r, -0.02f), (r, t * 0.6f), (r * 0.8f, t), (0f, t)), new(s * x, y, -f));
        }
        void Bolt(float x, float py, float f, Vector3 turn) => g.Group(turn, () => g.Turned(black, (0.045f, -0.02f), (0.045f, 0.04f), (0f, 0.04f)), new(x, py, -f));
        (float, float)[] Wound(float r, float up, float f0, float step, int n) => Enumerable.Range(0, 2 * n + 1).Select(i => (i % 2 == 0 ? r : r + up, f0 + i * step / 2f)).ToArray(); // wire laid turn beside turn
        // A dial facing whoever holds the tool: lit marks round it, the last ones dark, and a needle.
        void Dial(float y, float back, float r) => g.Group(new(90, 0, 0), () =>
        {
            for (int i = 0; i < 7; i++) g.Group(new(0, 130 - i * 43.3f, 0), () => g.Slab(i < 5 ? glow : core, Rect(r * 0.68f, r * 0.96f, -0.005f, 0.02f), -0.028f, 0.028f, 0f));
            g.Group(new(0, -46, 0), () => g.Slab(bright, Rect(-r * 0.12f, r * 0.6f, 0.012f, 0.03f), -0.014f, 0.014f, 0f));
        }, new(0, y, back));
        void Handle(GunStuff side) // the part the glove closes on, and the lever two fingers squeeze
        {
            Mid(polymer, 0.38f, 0.05f, g.Soft(0.035f, (0.24f, 0.14f), (0.2f, -0.12f), (0.1f, -0.2f), (0.14f, -0.34f), (0.02f, -0.42f), (0.05f, -0.56f), (-0.07f, -0.64f), (-0.04f, -0.78f), (-0.1f, -0.98f), (-0.5f, -0.93f), (-0.3f, -0.3f), (-0.4f, 0.0f), (-0.36f, 0.14f)));
            Mid(side, 0.44f, 0.05f, (-0.04f, -0.92f), (-0.06f, -1.1f), (-0.58f, -1.03f), (-0.54f, -0.86f));
            Mid(trim, 0.14f, 0f, (0.14f, 0.1f), (0.36f, 0.1f), (0.33f, -0.12f), (0.38f, -0.4f), (0.3f, -0.42f), (0.2f, -0.14f));
        }
        switch (design)
        {
            case "ring": // a round motor housing, and out before it an open ring of coils on three arms, the emitter in its middle
            {
                const float y = 0.5f, at = 2.62f, wide = 0.6f;
                // The housing: painted shells before and behind a bright band, a finned cap to the eye.
                Lathe(round, y, 0, (0.34f, -0.8f), (0.46f, -0.78f), (0.52f, -0.62f), (0.52f, -0.12f), (0.47f, -0.06f));
                Lathe(trim, y, 0, (0.48f, -0.1f), (0.48f, 0.12f));
                for (int k = 0; k < 6; k++) { float a = k * 60 + 30; Bolt(-MathF.Sin(a * MathF.PI / 180f) * 0.475f, y + MathF.Cos(a * MathF.PI / 180f) * 0.475f, 0.01f, new(0, 0, a)); }
                Lathe(round, y, 0, (0.47f, 0.08f), (0.52f, 0.14f), (0.52f, 0.66f), (0.4f, 0.98f), (0.2f, 1.0f));
                Lathe(black, y, 0, (0.365f, -1.05f), (0.46f, -0.98f), (0.375f, -0.92f), (0.46f, -0.86f), (0.4f, -0.77f));
                Lathe(trim, y, 0, (0.28f, -1.05f), (0.3f, -1.11f), (0.36f, -1.11f), (0.365f, -1.03f));
                Lathe(black, y, 0, (0f, -1.05f), (0.3f, -1.05f));
                Dial(y, 1.05f, 0.27f);
                // Along its top a spine with the lit gauge let into it.
                Mid(second, 0.34f, 0.05f, (-0.7f, 0.86f), (0.72f, 0.86f), (0.62f, 1.05f), (0.5f, 1.13f), (-0.52f, 1.13f), (-0.62f, 1.05f));
                Mid(black, 0.2f, 0.02f, Rect(-0.45f, 0.42f, 1.1f, 1.165f));
                for (int i = 0; i < 4; i++) Box(i < 3 ? glow : bright, -0.4f + i * 0.21f, -0.25f + i * 0.21f, 1.14f, 1.185f, 0.12f, 0f, 0.01f);
                // Its foot, down to the handle; a cooling pipe each side.
                Mid(core, 0.46f, 0.06f, (-0.62f, -0.04f), (0.86f, 0.02f), (0.96f, 0.3f), (-0.7f, 0.3f));
                foreach (float s in new[] { -1f, 1f }) g.Tube(copper, 0.039f, (s * 0.24f, 0.12f, -0.35f), (s * 0.58f, 0.1f, 0.2f), (s * 0.2f, 0.36f, 1.26f));
                // The neck, and three arms out to the ring.
                Lathe(core, y, 0, (0.34f, 0.96f), (0.34f, 1.1f), (0.25f, 1.14f), (0.2f, 1.9f));
                Lathe(trim, y, 0, (0.24f, 1.18f), (0.37f, 1.19f), (0.37f, 1.34f), (0.22f, 1.37f));
                foreach (int a in new[] { 60, 180, 300 })
                    g.Group(new(0, 0, a), () =>
                    {
                        g.Slab(main, new[] { (1.16f, 0.22f), (1.5f, 0.22f), (2.4f, 0.47f), (2.78f, 0.47f), (2.78f, 0.73f), (2.36f, 0.74f), (1.4f, 0.44f), (1.16f, 0.42f) }, -0.12f, 0.12f, 0.035f);
                        g.Slab(black, Rect(2.46f, 2.72f, 0.7f, 0.78f), -0.16f, 0.16f, 0f);
                        g.Group(new(-90, 0, 0), () => { g.Turned(brass, (0.078f, 2.7f), (0.078f, 2.88f), (0.05f, 3.02f), (0.03f, 3.02f)); g.Turned(hole, (0.031f, 3.015f), (0f, 3.015f)); }, new(0, wide, 0));
                    }, new(0, y, 0));
                Lathe(core, y, 0, (wide - 0.08f, at - 0.08f), (wide + 0.08f, at - 0.08f), (wide + 0.08f, at + 0.08f), (wide - 0.08f, at + 0.08f), (wide - 0.08f, at - 0.08f));
                foreach (int a in new[] { 0, 120, 240 }) for (int k = -1; k <= 1; k++)
                    g.Group(new(0, 0, a + k * 24), () => g.Group(new(0, 0, 90), () => g.Turned(wire, (0.105f, -0.08f), (0.14f, 0f), (0.105f, 0.08f)), new(0, wide, 0)), new(0, y, -at)); // three windings between each two arms
                // The emitter: a clay post in the ring's middle with a bright bead at its tip.
                Lathe(clay, y, 0, (0.14f, 1.84f), (0.24f, 1.94f), (0.12f, 2.02f), (0.2f, 2.12f), (0.1f, 2.2f), (0.16f, 2.29f), (0.08f, 2.36f));
                Lathe(trim, y, 0, (0.1f, 2.3f), (0.06f, 2.86f));
                g.Ball(glow, 0.11f, 0.22f, new(0, y, -2.95f));
                Handle(main);
                break;
            }
            case "reel": // a wound reel lying across the hand, and a flat, wide head the width of a wall scraper
            {
                const float f0 = 0.3f, y = 0.6f;
                Mid(core, 0.5f, 0.06f, (-0.86f, 0.02f), (1.3f, 0.02f), (1.62f, 0.2f), (1.62f, 0.62f), (1.1f, 0.7f), (-0.7f, 0.6f));
                Across(f0, y, () =>
                {
                    g.Turned(wire, Wound(0.44f, 0.075f, -0.3f, 0.15f, 4));
                });
                foreach (float s in new[] { -1f, 1f }) g.Group(new(0, 0, s * -90), () =>
                {
                    g.Turned(main, (0.4f, 0.27f), (0.6f, 0.28f), (0.6f, 0.38f), (0.54f, 0.45f), (0.38f, 0.45f), (0.2f, 0.4f));
                    g.Turned(trim, (0.22f, 0.39f), (0.2f, 0.5f), (0.13f, 0.52f), (0.12f, 0.48f));
                    g.Turned(glow, (0.12f, 0.49f), (0f, 0.49f));
                    for (int k = 0; k < 4; k++) { float a = (k * 90 + 45) * MathF.PI / 180f; g.Group(Vector3.Zero, () => g.Turned(black, (0.045f, 0.43f), (0.045f, 0.49f), (0f, 0.49f)), new(0.46f * MathF.Cos(a), 0, 0.46f * MathF.Sin(a))); }
                    for (int k = 0; k < 6; k++) { float a = k * 60 * MathF.PI / 180f; g.Disc(hole, 0.05f, new(0.29f * MathF.Cos(a), 0.4285f, 0.29f * MathF.Sin(a))); }
                }, new(0, y, -f0));
                // The strap over it, from the dash to the head.
                Vector3[] arc = Enumerable.Range(0, 9).Select(k => { float a = (18 + k * 18.75f) * MathF.PI / 180f; return new Vector3(f0 + 0.555f * MathF.Cos(a), y + 0.555f * MathF.Sin(a), 0); }).ToArray();
                g.Swept(second, arc, 0.13f, 0.24f, 0.02f, Vector3.Zero, new(0, 90, 0));
                // The dash, tilted to the eye: a lit gauge and two keys.
                Mid(main, 0.62f, 0.06f, g.Soft(0.08f, (-0.42f, 0.1f), (-0.36f, 0.86f), (-0.6f, 0.98f), (-1.06f, 0.42f), (-1.0f, 0.1f)));
                g.Group(new(50.6f, 0, 0), () =>
                {
                    g.Slab(black, Rect(-0.24f, 0.24f, -0.02f, 0.045f), -0.23f, 0.23f, 0.02f);
                    for (int i = 0; i < 5; i++) g.Slab(i < 4 ? glow : bright, Rect(-0.04f, 0.18f, 0.03f, 0.06f), -0.17f + i * 0.072f, -0.12f + i * 0.072f, 0f);
                    foreach (float s in new[] { -1f, 1f }) g.Slab(s < 0 ? second : trim, Rect(-0.19f, -0.09f, 0.03f, 0.07f), s * 0.09f - 0.065f, s * 0.09f + 0.065f, 0.012f);
                }, new(0, 0.71f, 0.84f));
                // The head: two plates that open out to a wide mouth, clay blocks and the lit bar between them, a comb of points on each lip.
                Plan(main, 0.68f, 0.86f, 0.04f, g.Soft(0.1f, (0.86f, -0.3f), (1.7f, -0.3f), (2.6f, -0.56f), (2.86f, -0.56f), (2.86f, 0.56f), (2.6f, 0.56f), (1.7f, 0.3f), (0.86f, 0.3f)));
                Plan(core, 0.1f, 0.26f, 0.04f, (1.2f, -0.28f), (1.7f, -0.28f), (2.6f, -0.54f), (2.8f, -0.54f), (2.8f, 0.54f), (2.6f, 0.54f), (1.7f, 0.28f), (1.2f, 0.28f));
                Plan(core, 0.25f, 0.69f, 0f, (1.5f, -0.2f), (2.3f, -0.36f), (2.3f, 0.36f), (1.5f, 0.2f));
                Plan(trim, 0.6f, 0.7f, 0.02f, (2.3f, -0.5f), (3.0f, -0.52f), (3.0f, 0.52f), (2.3f, 0.5f));
                Plan(trim, 0.24f, 0.34f, 0.02f, (2.3f, -0.5f), (3.0f, -0.52f), (3.0f, 0.52f), (2.3f, 0.5f));
                foreach (float s in new[] { -1f, 1f }) Box(clay, 2.3f, 2.78f, 0.33f, 0.61f, 0.14f, s * 0.4f, 0.03f);
                Box(glow, 2.28f, 2.56f, 0.38f, 0.56f, 0.64f, 0f, 0.03f);
                for (int i = -2; i <= 2; i++)
                {
                    foreach (var (py, w) in new[] { (0.65f, -1f), (0.29f, 1f) }) g.Slab(brass, new[] { (2.9f, py - 0.035f), (3.08f, py - 0.035f), (3.2f, py + w * 0.07f), (3.08f, py + 0.035f), (2.9f, py + 0.035f) }, i * 0.2f - 0.04f, i * 0.2f + 0.04f, 0f);
                }
                for (int i = 0; i < 3; i++) Box(hole, 1.94f, 2.36f, 0.84f, 0.866f, 0.1f, -0.22f + i * 0.22f, 0f);
                foreach (float s in new[] { -1f, 1f }) { g.Tube(rubber, 0.055f, (s * 0.24f, 0.14f, 0.5f), (s * 0.44f, 0.1f, 1.1f), (s * 0.24f, 0.44f, 1.9f)); g.Tube(copper, 0.035f, (s * 0.22f, 0.56f, 0.8f), (s * 0.4f, 0.48f, 1.6f), (s * 0.4f, 0.48f, 2.36f)); }
                foreach (var (bf, bx) in new[] { (1.2f, 0.2f), (2.68f, 0.44f) }) foreach (float s in new[] { -1f, 1f }) Bolt(s * bx, 0.85f, bf, Vector3.Zero);
                Handle(main);
                break;
            }
            case "jaw": // one bent bar for a frame, round the hand and back under it; a lit cell held open in it; two jaws that close on the arc
            {
                const float y = 0.5f;
                // The bar: from the front down round the knuckles to the handle's foot.
                var loop = new List<(float F, float Y)> { (1.3f, 0.2f), (1.3f, -0.02f), (1.22f, -0.5f), (0.95f, -0.9f), (0.55f, -1.08f), (0.0f, -1.1f), (-0.3f, -1.06f) };
                g.Swept(main, loop.Select(q => new Vector3(q.F, q.Y, 0)).ToArray(), 0.13f, 0.3f, 0.03f, Vector3.Zero, new(0, 90, 0));
                g.Swept(rubber, loop.Skip(2).Take(4).Select(q => new Vector3(q.F * 1.0f + 0.045f, q.Y - 0.045f, 0)).ToArray(), 0.1f, 0.2f, 0.02f, Vector3.Zero, new(0, 90, 0));
                // The tray, its two rails and the cap at its back.
                Mid(core, 0.5f, 0.05f, (-1.0f, -0.0f), (1.42f, 0.0f), (1.42f, 0.24f), (-1.0f, 0.24f));
                Both(main, 0.3f, 0.42f, 0.035f, (-1.16f, 0.12f), (-1.1f, 0.06f), (1.5f, 0.06f), (1.5f, 0.86f), (1.24f, 0.86f), (1.16f, 0.8f), (1.04f, 0.52f), (0.94f, 0.46f), (-0.68f, 0.46f), (-0.78f, 0.52f), (-0.9f, 0.76f), (-0.98f, 0.8f), (-1.16f, 0.8f));
                Lathe(round, y + 0.04f, 0, (0.27f, -1.28f), (0.26f, -1.34f), (0.39f, -1.31f), (0.46f, -1.16f), (0.46f, -0.98f), (0.42f, -0.94f), (0.2f, -0.94f));
                // The cell's cap, turned by a bar across it.
                Lathe(core, y + 0.04f, 0, (0f, -1.29f), (0.27f, -1.29f));
                Lathe(glow, y + 0.04f, 0, (0.2f, -1.3f), (0.25f, -1.3f));
                g.Group(new(0, 0, 90), () => g.Slab(trim, Rect(-1.42f, -1.26f, -0.19f, 0.19f), -0.045f, 0.045f, 0.02f), new(0, y + 0.04f, 0));
                // The cell: lit, wound with wire, between two clay collars, four rods along it.
                Lathe(cell, y + 0.06f, 0, (0.21f, -0.86f), (0.21f, 0.98f));
                for (int i = 0; i < 8; i++) { float f = -0.72f + i * 0.21f; Lathe(wire, y + 0.06f, 0, (0.2f, f - 0.05f), (0.248f, f), (0.2f, f + 0.05f)); }
                foreach (float f in new[] { -0.94f, 0.88f }) Lathe(clay, y + 0.06f, 0, (0.2f, f), (0.34f, f + 0.02f), (0.34f, f + 0.14f), (0.2f, f + 0.16f));
                foreach (int a in new[] { 50, 310 }) g.Group(new(0, 0, a), () => g.Tube(black, 0.035f, (0, 0.31f, -0.9f), (0, 0.31f, 0.98f)), new(0, y + 0.06f, 0));
                // The head block, and the pin the jaws turn on.
                Mid(second, 0.62f, 0.07f, g.Soft(0.1f, (1.0f, 0.06f), (1.72f, 0.12f), (1.86f, 0.3f), (1.86f, 0.72f), (1.7f, 0.94f), (1.08f, 0.94f)));
                Mid(black, 0.26f, 0.02f, Rect(1.18f, 1.6f, 0.9f, 0.975f));
                for (int i = 0; i < 3; i++) Box(glow, 1.24f + i * 0.115f, 1.32f + i * 0.115f, 0.95f, 0.995f, 0.16f, 0f, 0.01f);
                Pins(trim, 1.62f, y, 0.3f, 0.15f, 0.08f);
                foreach (float s in new[] { 1f, -1f })
                {
                    (float, float)[] Jaw(params (float F, float D)[] p) => p.Select(q => (q.F, y + s * q.D)).ToArray();
                    Mid(main, 0.4f, 0.05f, Jaw((1.7f, 0.06f), (1.7f, 0.36f), (1.86f, 0.47f), (2.08f, 0.53f), (2.4f, 0.53f), (2.64f, 0.46f), (2.84f, 0.35f), (2.8f, 0.23f), (2.42f, 0.32f), (2.12f, 0.27f), (1.96f, 0.06f)));
                    Mid(trim, 0.26f, 0.03f, Jaw((2.7f, 0.25f), (2.74f, 0.4f), (3.0f, 0.29f), (3.22f, 0.1f), (3.16f, 0.06f), (2.96f, 0.17f)));
                    for (int i = 0; i < 3; i++) Mid(trim, 0.27f, 0.01f, (2.84f + i * 0.1f, y + s * (0.2f - i * 0.05f)), (2.9f + i * 0.1f, y + s * (0.17f - i * 0.05f)), (2.84f + i * 0.1f, y + s * (0.13f - i * 0.04f)));
                    foreach (float x in new[] { -1f, 1f }) g.Tube(rubber, 0.039f, (x * 0.24f, y + s * 0.3f, 1.6f), (x * 0.3f, y + s * 0.44f, 2.1f), (x * 0.12f, y + s * 0.34f, 2.8f));
                }
                Lathe(clay, y, 0, (0.24f, 1.8f), (0.24f, 1.92f), (0.16f, 1.97f), (0.19f, 2.05f), (0.09f, 2.18f));
                Lathe(brass, y, 0, (0.09f, 2.14f), (0.09f, 2.3f), (0.05f, 2.4f), (0f, 2.4f));
                g.Ball(glow, 0.1f, 0.2f, new(0, y, -2.46f));
                Handle(polymer);
                break;
            }
        }
        return g;
    }
}
