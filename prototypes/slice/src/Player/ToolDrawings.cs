using System;
using System.Linq;
using Godot;
using Slice.Arms;

namespace Slice.Player;

/// <summary>
/// The hand tools as drawn (the owner's picks of the drawings, 29 Dec), each a body of its own in its own colour: the Sleeper tool a
/// copper reel lying across the hand with a flat, wide head whose two combs throw the lightning; the plating gun a lit cell in an
/// open tray with two jaws round its emitter; the paint gun a round motor with a wound ring on three arms and a nozzle on each; the
/// mining drill a gear head with its motor standing on it and three toothed cones that roll over the rock; the plasma drill a flaring
/// shroud with a cutting wheel burning across its mouth. In the guns' own frame and finish (<see cref="GunMesher"/>, <see cref="GunFinish"/>): the grip's top the origin, tenths of a metre.
/// None has a bore, as none fires a shot. Its lamps are one mesh beside the body, lit by what the tool is set to (<see cref="GunFinish.Lens"/>).
/// </summary>
public static class ToolDrawings
{
    /// <summary>Whether this is one of the drawn tools.</summary>
    public static bool Has(string id) => id is "sleeper-tool" or MiningDrill or PlasmaDrill or "plating-gun" or "paint-gun";

    public const string MiningDrill = "mining-drill", PlasmaDrill = "plasma-drill";

    /// <summary>What turns while a tool works: a mesh of its own in the near drawing (the stages after the lamps', in this order), about its frame's y, this many times as fast as the head and on the head or not.</summary>
    public readonly record struct Turning(Transform3D About, float Rate, bool OnHead)
    {
        /// <summary>How the part stands once the head has turned this far, radians; <paramref name="head"/>: how the head stands, set by the head itself, which comes first.</summary>
        public Transform3D Turned(float turned, ref Transform3D head)
        {
            Transform3D own = About * new Transform3D(new Basis(Vector3.Up, turned * Rate), Vector3.Zero) * About.AffineInverse();
            return OnHead ? head * own : head = own;
        }
    }

    /// <summary>A tool's turning parts, the head first, in the tool's own frame, m.</summary>
    public static Turning[] Turns(string id)
    {
        static Transform3D At(float x, float y, float f) => new(Basis.Identity, new Vector3(x, y, -f) * GunMesher.Tenth);
        static Transform3D Turn(Vector3 axis, float degrees) => new(new Basis(axis, Mathf.DegToRad(degrees)), Vector3.Zero);
        var head = new Turning(At(0f, Axis, 0f) * Turn(Vector3.Right, -90f), 1f, false);
        return id switch
        {
            PlasmaDrill => new[] { head },
            MiningDrill => Enumerable.Range(0, Cones).Select(k => new Turning(At(0f, Axis, Forward) * Turn(Vector3.Back, k * 360f / Cones) * At(0f, ConeOut, ConeAt) * Turn(Vector3.Right, ConeLean), -1.7f, true)).Prepend(head).ToArray(),
            _ => Array.Empty<Turning>(),
        };
    }

    /// <summary>The drills' axis over the handle's top, and the mining drill's cones: how many, how far off the axis, how far forward and how far over each leans in; tenths of a metre, degrees.</summary>
    const float Axis = 0.5f, ConeOut = 0.42f, ConeAt = 2.85f, ConeLean = -138f;
    const int Cones = 3;

    /// <summary>A tool's drawing by its item's id: near for the hand before the eye, or lighter, as others carry it and as it hangs.</summary>
    public static GunMesher Draw(string id, bool near)
    {
        var g = new GunMesher(near);
        static GunStuff Metal(string b, string d, string e) => new(b, d) { Edge = e, Grain = 2.6f, Bump = 0.12f, Streak = 0.9f, Metal = 1f, Rough = 0.35f };
        static GunStuff Paint(string c, string d) => new(c, d) { Edge = new Color(c).Lightened(0.45f).ToHtml(false), Bump = 0.06f, Grain = 1.7f, Rough = 0.5f };
        // A round shell's facets lie at a slant all over, so its worn tone is kept close to its own.
        static GunStuff Round(string c, string d) => Paint(c, d) with { Edge = new Color(c).Lightened(0.14f).ToHtml(false) };
        GunStuff core = Metal("363c47", "20242c", "7f8a9a"), black = Metal("3b3d42", "202226", "8b9098"), trim = Metal("98a3b1", "66707d", "dfe7f0"),
            copper = Metal("d98a4e", "9c5a2c", "ffc79a"), wire = Metal("cf8044", "8e4f22", "b56c36"), brass = Metal("c79a45", "82601f", "ffe3a0"),
            polymer = new("343a41", "24282e") { Edge = "5f6972", Bump = 0.08f, Grain = 5f, Rough = 0.8f }, rubber = new("2a2c30", "18191c") { Edge = "565a62", Bump = 0.08f },
            hole = new("0c0d0f", "070809") { Edge = "0c0d0f", Bump = 0f, Rough = 1f }, clay = new("ede8dc", "cfc8b8") { Edge = "ffffff", Bump = 0.03f, Rough = 0.25f };
        // The lamps: before the eye drawn in white, to take the colour of what the tool is set to; in others' hands teal, in the body's own mesh.
        string lit = near ? "ffffff" : "2ec4b6", dim = near ? "a8a8a8" : "1c7f78";
        GunStuff lamp = new(lit, lit) { Edge = "ffffff", Lit = 1f, Bump = 0f }, cell = new(dim, dim) { Edge = lit, Lit = 0.55f, Bump = 0f, Grain = 4f };
        void Lit(Action draw) => g.Stage(0, draw);

        void Mid(GunStuff m, float w, float edge, params (float F, float Y)[] line) => g.Slab(m, line, -w / 2f, w / 2f, edge);
        void Both(GunStuff m, float x0, float x1, float edge, params (float F, float Y)[] line)
        {
            g.Slab(m, line, x0, x1, edge);
            g.Slab(m, line, -x1, -x0, edge);
        }
        static (float, float)[] Rect(float f0, float f1, float y0, float y1) => new[] { (f0, y0), (f1, y0), (f1, y1), (f0, y1) };
        void Box(GunStuff m, float f0, float f1, float y0, float y1, float w, float x = 0f, float edge = 0.025f) => g.Slab(m, Rect(f0, f1, y0, y1), x - w / 2f, x + w / 2f, edge);
        void Lathe(GunStuff m, float y, params (float R, float F)[] line) => g.Group(new(-90, 0, 0), () => g.Turned(m, line), new(0, y, 0)); // along the tool, front last
        void Plan(GunStuff m, float y0, float y1, float edge, params (float F, float X)[] line) => g.Group(new(0, 0, 90), () => g.Slab(m, line, y0, y1, edge)); // a plate of this outline seen from above
        void Bolt(float x, float y, float f, Vector3 turn) { if (near) g.Group(turn, () => g.Turned(black, (0.045f, -0.02f), (0.045f, 0.04f), (0f, 0.04f)), new(x, y, -f)); }
        void Handle(GunStuff foot) // the part the glove closes on, and the lever two fingers squeeze: where the guns' grips are, so the same hand fits it
        {
            Mid(polymer, 0.38f, 0.05f, g.Soft(0.035f, (0.24f, 0.14f), (0.2f, -0.12f), (0.1f, -0.2f), (0.14f, -0.34f), (0.02f, -0.42f), (0.05f, -0.56f), (-0.07f, -0.64f), (-0.04f, -0.78f), (-0.1f, -0.98f), (-0.5f, -0.93f), (-0.3f, -0.3f), (-0.4f, 0f), (-0.36f, 0.14f)));
            Mid(foot, 0.44f, 0.05f, (-0.04f, -0.92f), (-0.06f, -1.1f), (-0.58f, -1.03f), (-0.54f, -0.86f));
            Mid(trim, 0.14f, 0f, (0.14f, 0.1f), (0.36f, 0.1f), (0.33f, -0.12f), (0.38f, -0.4f), (0.3f, -0.42f), (0.2f, -0.14f));
        }

        // Everything but the handle stands this much further forward, so the grip and the working end are both where the tools have always had them.
        void Body(Action draw) => g.Group(Vector3.Zero, draw, new(0, 0, -Forward));
        GunStuff steel = Metal("8b939d", "565e68", "e6ecf2"), hard = Metal("5a6069", "33383f", "c9d1da");
        switch (id)
        {
            case "sleeper-tool": // the reel
            {
                const float f0 = 0.3f, y = 0.6f;
                GunStuff main = Paint("dcd3ba", "bcb092"), second = Paint("8d8470", "6b6454");
                Handle(main);
                Body(() =>
                {
                    Mid(core, 0.5f, 0.06f, (-0.86f, 0.02f), (1.3f, 0.02f), (1.62f, 0.2f), (1.62f, 0.62f), (1.1f, 0.7f), (-0.7f, 0.6f));
                    // The wire laid turn beside turn, a flange each side, and the strap that lies on it.
                    g.Group(new(0, 0, -90), () => g.Turned(wire, Enumerable.Range(0, 9).Select(i => (i % 2 == 0 ? 0.44f : 0.515f, -0.3f + i * 0.075f)).ToArray()), new(0, y, -f0));
                    foreach (float s in new[] { -1f, 1f })
                        g.Group(new(0, 0, s * -90), () =>
                        {
                            g.Turned(main, (0.4f, 0.27f), (0.6f, 0.28f), (0.6f, 0.38f), (0.54f, 0.45f), (0.38f, 0.45f), (0.2f, 0.4f));
                            g.Turned(trim, (0.22f, 0.39f), (0.2f, 0.5f), (0.13f, 0.52f), (0.12f, 0.48f));
                            Lit(() => g.Turned(lamp, (0.12f, 0.49f), (0f, 0.49f)));
                            if (!near) return;
                            for (int k = 0; k < 4; k++) { float a = (k * 90 + 45) * MathF.PI / 180f; g.Group(Vector3.Zero, () => g.Turned(black, (0.045f, 0.43f), (0.045f, 0.49f), (0f, 0.49f)), new(0.46f * MathF.Cos(a), 0, 0.46f * MathF.Sin(a))); }
                            for (int k = 0; k < 6; k++) { float a = k * 60 * MathF.PI / 180f; g.Disc(hole, 0.05f, new(0.29f * MathF.Cos(a), 0.4285f, 0.29f * MathF.Sin(a))); }
                        }, new(0, y, -f0));
                    int bends = near ? 8 : 5;
                    g.Swept(second, Enumerable.Range(0, bends + 1).Select(k => { float a = (18 + k * 150f / bends) * MathF.PI / 180f; return new Vector3(f0 + 0.555f * MathF.Cos(a), y + 0.555f * MathF.Sin(a), 0); }).ToArray(), 0.13f, 0.24f, 0.02f, Vector3.Zero, new(0, 90, 0));
                    // The dash, tilted to the eye: a window lit in the colour of its mode, and a key for each of the two.
                    Mid(main, 0.62f, 0.06f, g.Soft(0.08f, (-0.42f, 0.1f), (-0.36f, 0.86f), (-0.6f, 0.98f), (-1.06f, 0.42f), (-1f, 0.1f)));
                    g.Group(new(50.6f, 0, 0), () =>
                    {
                        g.Slab(black, Rect(-0.24f, 0.24f, -0.02f, 0.045f), -0.23f, 0.23f, 0.02f);
                        Lit(() => g.Slab(lamp, Rect(-0.04f, 0.18f, 0.03f, 0.06f), -0.17f, 0.17f, 0f));
                        if (near) foreach (float s in new[] { -1f, 1f }) g.Slab(s < 0 ? second : trim, Rect(-0.19f, -0.09f, 0.03f, 0.07f), s * 0.09f - 0.065f, s * 0.09f + 0.065f, 0.012f);
                    }, new(0, 0.71f, 0.84f));
                    // The head: two plates that open out to a wide mouth, clay blocks and the lit bar between them, a comb of points on each lip.
                    Plan(main, 0.68f, 0.86f, 0.04f, g.Soft(0.1f, (0.86f, -0.3f), (1.7f, -0.3f), (2.6f, -0.56f), (2.86f, -0.56f), (2.86f, 0.56f), (2.6f, 0.56f), (1.7f, 0.3f), (0.86f, 0.3f)));
                    Plan(core, 0.1f, 0.26f, 0.04f, (1.2f, -0.28f), (1.7f, -0.28f), (2.6f, -0.54f), (2.8f, -0.54f), (2.8f, 0.54f), (2.6f, 0.54f), (1.7f, 0.28f), (1.2f, 0.28f));
                    Plan(core, 0.25f, 0.69f, 0f, (1.5f, -0.2f), (2.3f, -0.36f), (2.3f, 0.36f), (1.5f, 0.2f));
                    Plan(trim, 0.6f, 0.7f, 0.02f, (2.3f, -0.5f), (3f, -0.52f), (3f, 0.52f), (2.3f, 0.5f));
                    Plan(trim, 0.24f, 0.34f, 0.02f, (2.3f, -0.5f), (3f, -0.52f), (3f, 0.52f), (2.3f, 0.5f));
                    foreach (float s in new[] { -1f, 1f }) Box(clay, 2.3f, 2.78f, 0.33f, 0.61f, 0.14f, s * 0.4f, 0.03f);
                    Lit(() => Box(lamp, 2.28f, 2.56f, 0.38f, 0.56f, 0.64f, 0f, 0.03f));
                    for (int i = -2; i <= 2; i++)
                        foreach (var (py, w) in new[] { (0.65f, -1f), (0.29f, 1f) })
                            g.Slab(brass, new[] { (2.9f, py - 0.035f), (3.08f, py - 0.035f), (3.2f, py + w * 0.07f), (3.08f, py + 0.035f), (2.9f, py + 0.035f) }, i * 0.2f - 0.04f, i * 0.2f + 0.04f, 0f);
                    if (near) for (int i = 0; i < 3; i++) Box(hole, 1.94f, 2.36f, 0.84f, 0.866f, 0.1f, -0.22f + i * 0.22f, 0f);
                    foreach (float s in new[] { -1f, 1f })
                    {
                        g.Tube(rubber, 0.055f, (s * 0.24f, 0.14f, 0.5f), (s * 0.44f, 0.1f, 1.1f), (s * 0.24f, 0.44f, 1.9f));
                        g.Tube(copper, 0.035f, (s * 0.22f, 0.56f, 0.8f), (s * 0.4f, 0.48f, 1.6f), (s * 0.4f, 0.48f, 2.36f));
                        foreach (var (bf, bx) in new[] { (1.2f, 0.2f), (2.68f, 0.44f) }) Bolt(s * bx, 0.85f, bf, Vector3.Zero);
                    }
                });
                break;
            }
            case "plating-gun": // the jaws
            {
                const float y = 0.5f;
                GunStuff main = Paint("159c90", "0d6b66"), round = Round("159c90", "0d6b66"), second = Paint("d8cfb6", "b5aa8c");
                Handle(polymer);
                Body(() =>
                {
                    // One bent bar from the tray's front down round the knuckles to the handle's foot.
                    Vector3[] loop = new[] { (1.3f, 0.2f), (1.3f, -0.02f), (1.22f, -0.5f), (0.95f, -0.9f), (0.5f, -1.08f), (-0.2f, -1.1f), (-0.55f, -1.06f) }.Select(q => new Vector3(q.Item1, q.Item2, 0)).ToArray();
                    g.Swept(main, loop, 0.13f, 0.3f, 0.03f, Vector3.Zero, new(0, 90, 0));
                    if (near) g.Swept(rubber, loop.Skip(2).Take(4).Select(q => q + new Vector3(0.045f, -0.045f, 0)).ToArray(), 0.1f, 0.2f, 0.02f, Vector3.Zero, new(0, 90, 0));
                    // The tray, its two rails, and the cell's cap at its back with a bar to turn it by.
                    Mid(core, 0.5f, 0.05f, (-1f, 0f), (1.42f, 0f), (1.42f, 0.24f), (-1f, 0.24f));
                    Both(main, 0.3f, 0.42f, 0.035f, (-1.16f, 0.12f), (-1.1f, 0.06f), (1.5f, 0.06f), (1.5f, 0.86f), (1.24f, 0.86f), (1.16f, 0.8f), (1.04f, 0.52f), (0.94f, 0.46f), (-0.68f, 0.46f), (-0.78f, 0.52f), (-0.9f, 0.76f), (-0.98f, 0.8f), (-1.16f, 0.8f));
                    Lathe(round, y + 0.04f, (0.27f, -1.28f), (0.26f, -1.34f), (0.39f, -1.31f), (0.46f, -1.16f), (0.46f, -0.98f), (0.42f, -0.94f), (0.2f, -0.94f));
                    Lathe(core, y + 0.04f, (0f, -1.29f), (0.27f, -1.29f));
                    Lit(() => Lathe(lamp, y + 0.04f, (0.2f, -1.3f), (0.25f, -1.3f)));
                    g.Group(new(0, 0, 90), () => g.Slab(trim, Rect(-1.42f, -1.26f, -0.19f, 0.19f), -0.045f, 0.045f, 0.02f), new(0, y + 0.04f, 0));
                    // The cell: lit, wound with wire, between two clay collars, a rod along each side of its top.
                    Lit(() => Lathe(cell, y + 0.06f, (0.21f, -0.86f), (0.21f, 0.98f)));
                    int turns = near ? 8 : 4;
                    for (int i = 0; i < turns; i++) { float f = -0.72f + i * 1.47f / (turns - 1); Lathe(wire, y + 0.06f, (0.2f, f - 0.05f), (0.248f, f), (0.2f, f + 0.05f)); }
                    foreach (float f in new[] { -0.94f, 0.88f }) Lathe(clay, y + 0.06f, (0.2f, f), (0.34f, f + 0.02f), (0.34f, f + 0.14f), (0.2f, f + 0.16f));
                    foreach (int a in new[] { 50, 310 }) g.Group(new(0, 0, a), () => g.Tube(black, 0.035f, (0, 0.31f, -0.9f), (0, 0.31f, 0.98f)), new(0, y + 0.06f, 0));
                    // The head block with its lamp, and the pin the jaws turn on.
                    Mid(second, 0.62f, 0.07f, g.Soft(0.1f, (1f, 0.06f), (1.72f, 0.12f), (1.86f, 0.3f), (1.86f, 0.72f), (1.7f, 0.94f), (1.08f, 0.94f)));
                    Mid(black, 0.26f, 0.02f, Rect(1.18f, 1.6f, 0.9f, 0.975f));
                    Lit(() => Box(lamp, 1.24f, 1.55f, 0.95f, 0.995f, 0.16f, 0f, 0.01f));
                    foreach (float s in new[] { -1f, 1f }) g.Group(new(0, 0, s * -90), () => g.Turned(trim, (0.15f, -0.02f), (0.15f, 0.048f), (0.12f, 0.08f), (0f, 0.08f)), new(s * 0.3f, y, -1.62f));
                    foreach (float s in new[] { 1f, -1f })
                    {
                        (float, float)[] Jaw(params (float F, float D)[] p) => p.Select(q => (q.F, y + s * q.D)).ToArray();
                        Mid(main, 0.4f, 0.05f, Jaw((1.7f, 0.06f), (1.7f, 0.36f), (1.86f, 0.47f), (2.08f, 0.53f), (2.4f, 0.53f), (2.64f, 0.46f), (2.84f, 0.35f), (2.8f, 0.23f), (2.42f, 0.32f), (2.12f, 0.27f), (1.96f, 0.06f)));
                        Mid(trim, 0.26f, 0.03f, Jaw((2.7f, 0.25f), (2.74f, 0.4f), (3f, 0.29f), (3.22f, 0.1f), (3.16f, 0.06f), (2.96f, 0.17f)));
                        if (near) for (int i = 0; i < 3; i++) Mid(trim, 0.27f, 0.01f, Jaw((2.84f + i * 0.1f, 0.2f - i * 0.05f), (2.9f + i * 0.1f, 0.17f - i * 0.05f), (2.84f + i * 0.1f, 0.13f - i * 0.04f)));
                        foreach (float x in new[] { -1f, 1f }) g.Tube(rubber, 0.039f, (x * 0.24f, y + s * 0.3f, 1.6f), (x * 0.3f, y + s * 0.44f, 2.1f), (x * 0.12f, y + s * 0.34f, 2.8f));
                    }
                    // The emitter between them.
                    Lathe(clay, y, (0.24f, 1.8f), (0.24f, 1.92f), (0.16f, 1.97f), (0.19f, 2.05f), (0.09f, 2.18f));
                    Lathe(brass, y, (0.09f, 2.14f), (0.09f, 2.3f), (0.05f, 2.4f), (0f, 2.4f));
                    Lit(() => g.Ball(lamp, 0.1f, 0.2f, new(0, y, -2.46f)));
                });
                break;
            }
            case "paint-gun": // the ring
            {
                const float y = 0.5f, at = 2.72f, wide = 0.6f;
                GunStuff main = Paint("e85d04", "b04403"), round = Round("e85d04", "b04403"), second = Paint("d8cfb6", "b5aa8c");
                Handle(main);
                Body(() =>
                {
                    // The motor's housing: a painted shell before and behind a bright bolted band, a finned cap, and in it a lamp to the eye in the colour loaded.
                    Lathe(round, y, (0.34f, -0.8f), (0.46f, -0.78f), (0.52f, -0.62f), (0.52f, -0.12f), (0.47f, -0.06f));
                    Lathe(trim, y, (0.48f, -0.1f), (0.48f, 0.12f));
                    for (int k = 0; k < 6; k++) { float a = k * 60 + 30; Bolt(-MathF.Sin(a * MathF.PI / 180f) * 0.475f, y + MathF.Cos(a * MathF.PI / 180f) * 0.475f, 0.01f, new(0, 0, a)); }
                    Lathe(round, y, (0.47f, 0.08f), (0.52f, 0.14f), (0.52f, 0.66f), (0.4f, 0.98f), (0.2f, 1f));
                    Lathe(black, y, (0.365f, -1.05f), (0.46f, -0.98f), (0.375f, -0.92f), (0.46f, -0.86f), (0.4f, -0.77f));
                    Lathe(trim, y, (0.28f, -1.05f), (0.3f, -1.11f), (0.36f, -1.11f), (0.365f, -1.03f));
                    Lit(() => Lathe(lamp, y, (0f, -1.07f), (0.2f, -1.07f), (0.29f, -1.05f)));
                    // Along its top a spine with a lamp let into it; its foot, down to the handle; a pipe each side.
                    Mid(second, 0.34f, 0.05f, (-0.7f, 0.86f), (0.72f, 0.86f), (0.62f, 1.05f), (0.5f, 1.13f), (-0.52f, 1.13f), (-0.62f, 1.05f));
                    Mid(black, 0.2f, 0.02f, Rect(-0.45f, 0.42f, 1.1f, 1.165f));
                    Lit(() => Box(lamp, -0.4f, 0.37f, 1.14f, 1.185f, 0.12f, 0f, 0.01f));
                    Mid(core, 0.46f, 0.06f, (-0.62f, -0.04f), (0.86f, 0.02f), (0.96f, 0.3f), (-0.7f, 0.3f));
                    foreach (float s in new[] { -1f, 1f }) g.Tube(copper, 0.039f, (s * 0.24f, 0.12f, -0.35f), (s * 0.58f, 0.1f, 0.2f), (s * 0.2f, 0.36f, 1.26f));
                    // The neck, and three arms out to the ring, a nozzle at the end of each.
                    Lathe(core, y, (0.34f, 0.96f), (0.34f, 1.1f), (0.25f, 1.14f), (0.2f, 1.9f), (0f, 1.92f));
                    Lathe(trim, y, (0.24f, 1.18f), (0.37f, 1.19f), (0.37f, 1.34f), (0.22f, 1.37f));
                    foreach (int a in new[] { 60, 180, 300 })
                        g.Group(new(0, 0, a), () =>
                        {
                            g.Slab(main, new[] { (1.16f, 0.22f), (1.5f, 0.22f), (2.5f, 0.47f), (2.88f, 0.47f), (2.88f, 0.73f), (2.46f, 0.74f), (1.4f, 0.44f), (1.16f, 0.42f) }, -0.12f, 0.12f, 0.035f);
                            g.Slab(black, Rect(2.56f, 2.82f, 0.7f, 0.78f), -0.16f, 0.16f, 0f);
                            g.Group(new(-90, 0, 0), () =>
                            {
                                g.Turned(brass, (0.078f, 2.8f), (0.078f, 2.98f), (0.05f, 3.12f), (0.03f, 3.12f));
                                if (near) g.Turned(hole, (0.031f, 3.115f), (0f, 3.115f));
                            }, new(0, wide, 0));
                        }, new(0, y, 0));
                    Lathe(core, y, (wide - 0.08f, at - 0.08f), (wide + 0.08f, at - 0.08f), (wide + 0.08f, at + 0.08f), (wide - 0.08f, at + 0.08f), (wide - 0.08f, at - 0.08f));
                    foreach (int a in new[] { 0, 120, 240 })
                        for (int k = -1; k <= 1; k++)
                            g.Group(new(0, 0, a + k * 24), () => g.Group(new(0, 0, 90), () => g.Turned(wire, (0.105f, -0.08f), (0.14f, 0f), (0.105f, 0.08f)), new(0, wide, 0)), new(0, y, -at)); // three windings between each two arms
                    // The feed down its middle, and at its tip a lamp in the colour loaded.
                    Lathe(trim, y, (0.1f, 1.88f), (0.06f, 2.98f));
                    Lit(() => g.Ball(lamp, 0.11f, 0.22f, new(0, y, -3.07f)));
                });
                break;
            }
            case MiningDrill: // the gear head, its motor standing up on the back, and three toothed cones that roll as the head turns
            {
                const float y = Axis, on = ConeAt - 2.56f;
                GunStuff main = Paint("5fae4c", "3f7d34"), round = Round("5fae4c", "3f7d34"), second = Paint("d8cfb6", "b5aa8c");
                Handle(main);
                Body(() =>
                {
                    // The gear head: a deep, square-shouldered casing with a bolted cover each side.
                    Mid(main, 0.8f, 0.07f, g.Soft(0.12f, (-0.78f, 0.0f), (0.98f, 0.0f), (1.24f, 0.2f), (1.24f, 0.82f), (1.0f, 1.0f), (-0.5f, 0.92f), (-0.78f, 0.62f)));
                    foreach (float s in new[] { -1f, 1f }) g.Group(new(0, 0, s * -90), () =>
                    {
                        g.Turned(core, (0.36f, 0.36f), (0.36f, 0.43f), (0.31f, 0.46f), (0f, 0.46f));
                        g.Turned(trim, (0.13f, 0.45f), (0.12f, 0.52f), (0f, 0.53f));
                        for (int k = 0; k < 4 && near; k++) { float a = (k * 90 + 45) * MathF.PI / 180f; g.Group(Vector3.Zero, () => g.Turned(black, (0.04f, 0.44f), (0.04f, 0.49f), (0f, 0.49f)), new(0.25f * MathF.Cos(a), 0, 0.25f * MathF.Sin(a))); }
                    }, new(0, y, -0.62f));
                    // The motor on it, leant back: a ribbed can under a domed cap.
                    g.Group(new(28, 0, 0), () =>
                    {
                        g.Turned(second, (0.38f, -0.16f), (0.42f, 0.08f), (0.42f, 0.14f), (0.36f, 0.17f));
                        if (near) g.Turned(core, (0.35f, 0.16f), (0.4f, 0.24f), (0.35f, 0.32f), (0.4f, 0.4f), (0.35f, 0.47f));
                        else g.Turned(core, (0.38f, 0.16f), (0.38f, 0.47f));
                        g.Turned(round, (0.35f, 0.46f), (0.43f, 0.6f), (0.34f, 0.7f), (0f, 0.74f));
                    }, new(0, 0.9f, 0.02f));
                    // A lamp in its back, to the eye, and a pipe down each side to the chuck.
                    g.Group(new(47f, 0, 0), () => { g.Slab(black, Rect(-0.17f, 0.17f, -0.03f, 0.04f), -0.21f, 0.21f, 0.02f); Lit(() => g.Slab(lamp, Rect(-0.1f, 0.1f, 0.03f, 0.06f), -0.15f, 0.15f, 0f)); }, new(0, 0.775f, 0.66f));
                    foreach (float s in new[] { -1f, 1f }) g.Tube(copper, 0.045f, (s * 0.24f, 0.98f, 0.1f), (s * 0.24f, 1.1f, 0.42f), (s * 0.22f, 1.06f, 0.95f), (s * 0.2f, 0.84f, 1.28f));
                    // The chuck, and the neck the head turns on.
                    Lathe(trim, y, (0.44f, 1.2f), (0.44f, 1.3f), (0.34f, 1.34f));
                    Lathe(core, y, (0.34f, 1.33f), (0.34f, 1.62f));
                    Lathe(trim, y, (0.32f, 1.58f), (0.5f, 1.61f), (0.44f, 1.8f));
                });
                g.Stage(1, () => Body(() =>
                {
                    // The turning head: a hub with three legs.
                    Lathe(hard, y, (0.42f, 1.5f + on), (0.46f, 1.6f + on), (0.46f, 1.86f + on), (0.3f, 2.02f + on), (0f, 2.02f + on));
                    for (int k = 0; k < Cones; k++) g.Group(new(0, 0, k * 360f / Cones), () =>
                        g.Slab(hard, new[] { (1.7f + on, 0.18f), (2.3f + on, 0.24f), (2.62f + on, 0.36f), (2.56f + on, 0.56f), (2.2f + on, 0.58f), (1.7f + on, 0.5f) }, -0.17f, 0.17f, 0.04f), new(0, y, 0));
                }));
                for (int k = 0; k < Cones; k++) g.Stage(2 + k, () => Body(() => g.Group(new(0, 0, k * 360f / Cones), () =>
                    // On each leg a cone, leaning in to the middle, two rows of teeth on it.
                    g.Group(new(ConeLean, 0, 0), () =>
                    {
                        g.Turned(steel, (0.24f, -0.06f), (0.31f, 0.0f), (0.28f, 0.16f), (0f, 0.42f));
                        foreach (var (r, h, n, tall) in near ? new[] { (0.3f, 0.06f, 8, 0.12f), (0.21f, 0.24f, 4, 0.1f) } : new[] { (0.3f, 0.06f, 6, 0.12f) })
                            for (int t = 0; t < n; t++) g.Group(new(0, (t + k * 0.33f) * 360f / n, 0), () => g.Slab(trim, new[] { (r - 0.05f, h - 0.055f), (r + tall, h - 0.012f), (r + tall, h + 0.012f), (r - 0.05f, h + 0.055f) }, -0.035f, 0.035f, 0f));
                    }, new(0, ConeOut, -ConeAt)), new(0, y, 0))));
                break;
            }
            case PlasmaDrill: // the wheel: a cutting wheel as wide as its shroud's mouth, the fire showing between its cutters
            {
                const float y = Axis;
                GunStuff main = Paint("3f7fdc", "2a57a0"), round = Round("3f7fdc", "2a57a0"), second = Paint("d8cfb6", "b5aa8c"), secondRound = second with { Edge = "e2dbc8" },
                    glow = new("2ec4b6", "2ec4b6") { Edge = "ffffff", Lit = 1f, Bump = 0f };
                Handle(main);
                Body(() =>
                {
                    // The pack at its back: two cells side by side under a painted yoke.
                    Mid(core, 0.5f, 0.05f, (-0.8f, 0.0f), (1.2f, 0.0f), (1.2f, 0.5f), (-0.8f, 0.5f));
                    foreach (float s in new[] { -1f, 1f }) g.Group(new(-90, 0, 0), () =>
                    {
                        g.Turned(secondRound, (0f, -1.02f), (0.15f, -1.02f), (0.2f, -0.94f), (0.2f, 0.52f), (0.17f, 0.58f));
                        g.Turned(black, (0.19f, -0.5f), (0.225f, -0.48f), (0.225f, -0.34f), (0.19f, -0.32f));
                        Lit(() => g.Turned(lamp, (0f, -1.035f), (0.09f, -1.035f)));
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
                });
                g.Stage(1, () => Body(() =>
                {
                    // The wheel: a rim, six raked cutters from it to the hub, and a point in its middle.
                    Lathe(steel, y, (0.54f, 2.6f), (0.6f, 2.58f), (0.64f, 2.66f), (0.62f, 2.8f), (0.55f, 2.84f), (0.52f, 2.72f), (0.54f, 2.6f));
                    Lathe(hard, y, (0.2f, 2.54f), (0.22f, 2.82f), (0.16f, 2.92f), (0.09f, 2.96f), (0f, 3.2f));
                    for (int k = 0; k < 6; k++) g.Group(new(0, 0, k * 60), () =>
                    {
                        g.Group(new(0, 24, 0), () => g.Slab(hard, new[] { (-0.09f, 0.16f), (0.12f, 0.16f), (0.1f, 0.56f), (-0.09f, 0.56f) }, -0.07f, 0.07f, 0.02f), new(0, 0, -2.72f));
                        for (int t = 0; t < 3 && near; t++) g.Slab(trim, new[] { (2.76f, 0.24f + t * 0.12f), (2.94f, 0.28f + t * 0.12f), (2.76f, 0.33f + t * 0.12f) }, -0.045f, 0.045f, 0f);
                        g.Group(new(0, 0, 30), () => g.Slab(trim, new[] { (2.64f, 0.58f), (2.86f, 0.62f), (2.9f, 0.7f), (2.68f, 0.7f) }, -0.06f, 0.06f, 0f));
                    }, new(0, y, 0));
                }));
                break;
            }
            default: throw new ArgumentException($"no drawing of a tool {id}");
        }
        return g;
    }

    /// <summary>How far the bodies stand forward of the handle's own place, tenths of a metre.</summary>
    const float Forward = 0.25f;
}
