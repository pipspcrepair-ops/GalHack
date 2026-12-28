using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Slice.Arms;

/// <summary>
/// The hand guns as drawn (the owner's pick of the drawings, Dec): each its own outline, told from the next by it. Four makes: low
/// is raw iron, dark wood and hide; mid gunmetal and polymer; high a pale shell over a dark core; living flesh, chitin and horn.
/// A gun that fires something solid has a bore; a laser has a lens. In tenths of a metre (<see cref="GunMesher"/>), each muzzle
/// where <see cref="GalHack.Arms.GunLook"/> puts it.
/// </summary>
public static class GunDrawings
{
    static readonly HashSet<string> Drawn = new()
    {
        "tack-pistol", "line-rifle", "pump-scattergun", "break-launcher", "shoulder-tube", "prox-mine", "stage-rifle", "fork-gun", "bend-rounds",
        "pressure-thrower", "ball-musket", "crank-crossbow", "hunting-bow", "beam-rifle", "beam-pistol", "hornet-hive", "wormspitter",
    };

    /// <summary>Whether a row is one of the drawn guns; any other's look is generated.</summary>
    public static bool Has(string id) => Drawn.Contains(id);

    /// <summary>A gun's drawing by its row's id, near or as others carry it.</summary>
    public static GunMesher Draw(string id, bool near)
    {
        var g = new GunMesher(near);
        int fine = near ? 4 : 2; // into how many steps a quarter's bend goes
        static GunStuff Metal(string b, string d, string e) => new(b, d) { Edge = e, Grain = 2.6f, Bump = 0.12f, Streak = 0.9f, Metal = 1f, Rough = 0.35f };
        static GunStuff Lamp(string c) => new(c, c) { Edge = "ffffff", Lit = 1f, Bump = 0f };
        static GunStuff Paint(string c, string d) => new(c, d) { Edge = new Color(c).Lightened(0.4f).ToHtml(false), Bump = 0.06f, Grain = 2f, Rough = 0.5f };
        GunStuff raw = Metal("6a625a", "37322d", "b3a99b"), black = Metal("3b3d42", "202226", "8b9098"), brass = Metal("c79a45", "82601f", "ffe3a0"), gunmetal = Metal("626d79", "3a424c", "aab6c3"),
            core = Metal("363c47", "20242c", "7f8a9a"), trim = Metal("98a3b1", "66707d", "dfe7f0"), copper = Metal("d98a4e", "9c5a2c", "ffc79a"),
            wood = new("7a5030", "472b18") { Edge = "b58557", Streak = 1f, Grain = 1.6f, Bump = 0.15f, Rough = 0.6f }, hide = new("4a3526", "2b1e15") { Edge = "7d6049", Bump = 0.3f, Grain = 5f },
            polymer = new("343a41", "24282e") { Edge = "5f6972", Bump = 0.08f, Grain = 5f, Rough = 0.8f }, shell = new("e2e6ea", "c3c9d0") { Edge = "ffffff", Bump = 0.02f, Grain = 1.2f, Rough = 0.3f },
            hole = new("0c0d0f", "070809") { Edge = "0c0d0f", Bump = 0f, Rough = 1f }, rubber = new("2a2c30", "18191c") { Edge = "565a62", Bump = 0.08f }, tankRed = Paint("a83a28", "6d2218"),
            flesh = new("a3504e", "6e2c30") { Edge = "cf8a7e", Bump = 0.35f, Grain = 3.5f, Rough = 0.45f, Veins = 0.5f }, vessel = new("7a2f38", "4e1b22") { Bump = 0.2f },
            chitin = new("453030", "281a1c") { Edge = "8d6a5c", Bump = 0.25f, Grain = 3f, Rough = 0.4f, Metal = 0.15f }, horn = new("a48a5a", "6c5733") { Edge = "dcc896", Bump = 0.2f, Streak = 0.8f },
            cord = new("d8cba6", "a89a74") { Bump = 0.1f, Grain = 8f }, shaft = new("b08a58", "7c5d36") { Streak = 1f };

        void Plate(GunStuff m, float x0, float x1, float edge, params (float F, float Y)[] line) => g.Slab(m, line, x0, x1, edge);
        void Mid(GunStuff m, float w, float edge, params (float F, float Y)[] line) => Plate(m, -w / 2f, w / 2f, edge, line);
        // A panel lying on the right side of a part: only its outer side shows, and its rim if it stands out at all.
        void On(GunStuff m, float x0, float x1, float edge, params (float F, float Y)[] line) => g.Slab(m, line, x0, x1, edge, GunMesher.Sides.Right | (x1 - x0 < 0.025f ? 0 : GunMesher.Sides.Rim));
        void Both(GunStuff m, float x, float t, float edge, params (float F, float Y)[] line)
        {
            GunMesher.Sides rim = t < (near ? 0.015f : 0.025f) ? 0 : GunMesher.Sides.Rim;
            g.Slab(m, line, x - 0.01f, x + t, edge, GunMesher.Sides.Right | rim);
            g.Slab(m, line, -x - t, -x + 0.01f, edge, GunMesher.Sides.Left | rim);
        }
        static (float, float)[] Rect(float f0, float f1, float y0, float y1) => new[] { (f0, y0), (f1, y0), (f1, y1), (f0, y1) };
        void Box(GunStuff m, float f0, float f1, float y0, float y1, float w, float x = 0f, float edge = 0.025f) => g.Slab(m, Rect(f0, f1, y0, y1), x - w / 2f, x + w / 2f, edge);
        void Block(GunStuff m, float x, float y, float z, float edge, Vector3 at, Vector3? turn = null) => g.Group(turn ?? Vector3.Zero, () => Box(m, -z / 2f, z / 2f, -y / 2f, y / 2f, x, 0f, edge), at);
        void Lathe(GunStuff m, float y, float x, params (float R, float F)[] line) => g.Group(new(-90, 0, 0), () => g.Turned(m, line), new(x, y, 0)); // along the barrel, front last
        void Barrel(GunStuff m, float y, float r, float bore, float f0, float f1, float x = 0f)
        {
            Lathe(m, y, x, (r, f0), (r, f1 - 0.03f), (r - 0.03f, f1), (bore, f1), (bore * 0.96f, f1 - 0.6f));
            Lathe(hole, y, x, (bore * 0.98f, f1 - 0.4f), (0f, f1 - 0.4f));
        }
        void Hoop(GunStuff m, float y, float r, float w, float f, float x = 0f) => g.Ring(m, r, w, new(x, y, -f), new(90, 0, 0));
        void Eight(GunStuff m, float back, float front, float along) // an eight-sided barrel, flat between its corners
        {
            for (int k = 0; k < 8; k++)
                g.Group(new(0, 0, k * 45f), () =>
                {
                    float a = back * MathF.Sin(MathF.PI / 8f), b = front * MathF.Sin(MathF.PI / 8f), h = back * MathF.Cos(MathF.PI / 8f), l = front * MathF.Cos(MathF.PI / 8f);
                    g.Side(m, new(-a, h, along / 2f), new(a, h, along / 2f), new(b, l, -along / 2f), new(-b, l, -along / 2f), Vector3.Up);
                });
        }
        void Pin(GunStuff m, float f, float y, float x, float r, float t = 0.04f, bool slot = true)
        {
            foreach (float s in new[] { -1f, 1f })
            {
                if (near && t >= 0.015f) g.Group(new(0, 0, s * -90), () => g.Turned(m, (r, 0f), (r, t), (0f, t)), new(s * x, y, -f));
                else g.Disc(m, r, new(s * (x + t), y, -f), new(0, 0, s * -90));
                if (near && slot) g.Group(new(f * 700f % 90f, 0, 0), () => g.Slab(hole, Rect(-r * 0.75f, r * 0.75f, -r * 0.17f, r * 0.17f), -0.006f, 0.006f, 0f, s > 0f ? GunMesher.Sides.Right : GunMesher.Sides.Left), new(s * (x + t), y, -f));
            }
        }
        void Rail(GunStuff m, float f0, float f1, float y, float w = 0.2f)
        {
            Box(m, f0, f1, y, y + 0.05f, w * 0.75f, 0f, 0.01f);
            int n = (int)((f1 - f0) / (near ? 0.12f : 0.24f));
            for (int i = 0; i < n; i++) { float a = f0 + (i + 0.5f) * (f1 - f0) / n, h = (f1 - f0) / n * 0.3f; Mid(m, w, 0.012f, (a - h, y + 0.045f), (a + h, y + 0.045f), (a + h, y + 0.105f), (a - h, y + 0.105f)); }
        }
        void Guard(GunStuff m, float f0, float f1, float y0, float y1, float w = 0.12f, float t = 0.045f) // a bent strap round the trigger
        {
            const float r = 0.16f;
            Vector3 Bend(float f, float way, float a) => new(f + way * (r - r * MathF.Cos(a)), y1 + r - r * MathF.Sin(a), 0);
            var line = Enumerable.Range(0, fine + 1).Select(k => Bend(f1, -1f, MathF.PI / 2f * k / fine)).Concat(Enumerable.Range(0, fine + 1).Select(k => Bend(f0, 1f, MathF.PI / 2f * (fine - k) / fine)));
            g.Swept(m, line.Prepend(new(f1, y0, 0)).Append(new(f0, y0, 0)).ToArray(), t, w, 0.012f, Vector3.Zero, new(0, 90, 0));
        }
        void Trigger(GunStuff m, float f, float y) => Mid(m, 0.07f, 0.012f, g.Soft(0.05f, (f - 0.05f, y), (f + 0.05f, y), (f + 0.035f, y - 0.13f), (f + 0.1f, y - 0.29f), (f + 0.05f, y - 0.3f), (f - 0.03f, y - 0.16f)));
        void Grip(GunStuff m, GunStuff side, float w, int kind) // the hand's part, 1 long, sloping back: 0 slabs and screws, 1 moulded with finger swells, 2 smooth with an inlay
        {
            if (kind == 1)
            {
                Mid(m, w, 0.05f, g.Soft(0.06f, (0.24f, 0.14f), (0.2f, -0.12f), (0.1f, -0.2f), (0.14f, -0.34f), (0.02f, -0.42f), (0.05f, -0.56f), (-0.07f, -0.64f), (-0.04f, -0.78f), (-0.1f, -0.98f), (-0.5f, -0.93f), (-0.3f, -0.3f), (-0.4f, 0.0f), (-0.36f, 0.14f)));
                for (int i = 0; i < 5; i++) { float y = -0.3f - i * 0.11f, f = -0.03f - i * 0.045f; Both(side, w / 2f, 0.014f, 0.006f, (f - 0.17f, y - 0.03f), (f + 0.06f, y + 0.03f), (f + 0.05f, y + 0.075f), (f - 0.18f, y + 0.015f)); }
                Mid(side, w * 1.06f, 0.02f, (-0.08f, -0.94f), (-0.1f, -1.03f), (-0.52f, -0.98f), (-0.5f, -0.9f));
                return;
            }
            Mid(m, w * 0.62f, 0.03f, g.Soft(0.08f, (0.22f, 0.12f), (0.14f, -0.3f), (-0.06f, -0.98f), (-0.46f, -0.92f), (-0.24f, -0.25f), (-0.3f, 0.12f)));
            Both(side, w * 0.3f, w * 0.2f, 0.045f, g.Soft(0.09f, (0.13f, 0.02f), (0.08f, -0.3f), (-0.1f, -0.9f), (-0.4f, -0.86f), (-0.19f, -0.25f), (-0.23f, 0.02f)));
            if (kind != 0) return;
            Pin(brass, -0.03f, -0.13f, w * 0.5f, 0.045f, 0.012f);
            Pin(brass, -0.21f, -0.74f, w * 0.5f, 0.045f, 0.012f);
        }
        void Butt(GunStuff pad, float f, float y0, float y1, float w)
        {
            Mid(pad, w, 0.05f, g.Soft(0.08f, (f, y0), (f, y1), (f - 0.14f, y1 - 0.02f), (f - 0.1f, (y0 + y1) / 2f), (f - 0.14f, y0 + 0.02f)));
            for (int i = 1; i < 6; i++) { float y = y0 + (y1 - y0) * i / 6f; Both(hole, w / 2f, 0.006f, 0.002f, Rect(f - 0.085f, f - 0.03f, y - 0.014f, y + 0.014f)); }
        }
        void Slots(float x, float f0, float f1, float y0, float y1, int n, float lean = 0.05f, GunStuff m = null)
        {
            for (int i = 0; i < n; i++) { float f = f0 + (i + 0.5f) * (f1 - f0) / n, h = (f1 - f0) / n * 0.27f; Both(m ?? hole, x, 0.008f, 0.002f, (f - h - lean, y0), (f + h - lean, y0), (f + h + lean, y1), (f - h + lean, y1)); }
        }
        void Cell(GunStuff glow, float f, float y1, float w) // a power cell in its well: a dark case, a lit gauge, finger notches
        {
            Mid(core, w, 0.035f, g.Soft(0.05f, (f - 0.26f, y1), (f + 0.26f, y1), (f + 0.22f, y1 - 0.66f), (f - 0.22f, y1 - 0.66f)));
            Mid(trim, w * 1.08f, 0.02f, (f - 0.24f, y1 - 0.62f), (f + 0.24f, y1 - 0.62f), (f + 0.23f, y1 - 0.72f), (f - 0.23f, y1 - 0.72f));
            for (int i = 0; i < 4; i++) Both(glow, w / 2f, 0.012f, 0.004f, Rect(f - 0.09f, f + 0.09f, y1 - 0.52f + i * 0.1f, y1 - 0.45f + i * 0.1f));
        }
        void Scope(float f0, float f1, float y, string lens)
        {
            float m = (f0 + f1) / 2f;
            Lathe(core, y, 0, (0f, f0), (0.12f, f0), (0.14f, f0 + 0.03f), (0.14f, f0 + 0.3f), (0.095f, f0 + 0.38f), (0.095f, f1 - 0.5f), (0.17f, f1 - 0.32f), (0.17f, f1 - 0.03f), (0.15f, f1), (0.135f, f1), (0.135f, f1 - 0.06f));
            Lathe(Lamp(lens), y, 0, (0.12f, f1 - 0.05f), (0f, f1 - 0.03f));
            Lathe(trim, y, 0, (0.09f, m - 0.09f), (0.12f, m - 0.09f), (0.12f, m + 0.09f), (0.09f, m + 0.09f));
            g.Rod(trim, 0.06f, 0.1f, new(0, y + 0.13f, -m));
            g.Rod(trim, 0.055f, 0.1f, new(0.13f, y, -m), new(0, 0, 90));
            foreach (float f in new[] { f0 + 0.48f, f1 - 0.62f }) { Hoop(core, y, 0.105f, 0.025f, f); Box(core, f - 0.06f, f + 0.06f, y - 0.24f, y - 0.08f, 0.12f); }
        }
        void SkeletonStock(GunStuff m, GunStuff pad, float back, float y, float h)
        {
            Mid(m, 0.16f, 0.03f, g.Soft(0.07f, (back + 0.12f, y + 0.12f), (back + 0.12f, y - 0.06f), (back - 1.9f, y - 0.06f), (back - 2.12f, y - h), (back - 2.28f, y - h), (back - 2.28f, y + 0.12f)));
            Mid(m, 0.12f, 0.025f, (back + 0.12f, y - h * 0.62f), (back + 0.12f, y - h * 0.4f), (back - 0.3f, y - h * 0.46f), (back - 2.1f, y - h + 0.16f), (back - 2.1f, y - h));
            Mid(m, 0.1f, 0.02f, (back - 0.86f, y), (back - 1.02f, y), (back - 1.16f, y - h * 0.72f), (back - 1.0f, y - h * 0.7f));
            Pin(trim, back - 0.94f, y + 0.03f, 0.075f, 0.05f, 0.012f);
            Butt(pad, back - 2.27f, y - h - 0.08f, y + 0.16f, 0.28f);
        }
        switch (id)
        {
            case "tack-pistol": // pipe and folded plate, riveted, a sheet sleeve with holes round the barrel
            {
                Mid(raw, 0.46f, 0.03f, (-0.57f, 0.12f), (0.93f, 0.12f), (0.93f, 0.7f), (0.82f, 0.8f), (-0.44f, 0.8f), (-0.57f, 0.62f));
                Mid(black, 0.3f, 0.02f, (-0.5f, 0.78f), (0.8f, 0.78f), (0.76f, 0.86f), (-0.42f, 0.86f));
                Both(black, 0.23f, 0.03f, 0.012f, (0.3f, 0.2f), (0.88f, 0.2f), (0.88f, 0.44f), (0.3f, 0.44f));
                foreach (var (f, y) in new[] { (-0.45f, 0.24f), (-0.45f, 0.58f), (0.2f, 0.22f), (0.38f, 0.32f), (0.8f, 0.32f), (0.82f, 0.62f) }) Pin(raw, f, y, f is > 0.3f and < 0.81f ? 0.26f : 0.23f, 0.035f, 0.02f, false);
                On(hole, 0.222f, 0.236f, 0.002f, Rect(-0.12f, 0.46f, 0.52f, 0.7f));
                On(brass, 0.222f, 0.24f, 0.004f, Rect(0.0f, 0.4f, 0.56f, 0.65f)); // the port, a round in it
                g.Tube(black, 0.035f, (0.2f, 0.6f, -0.2f), (0.44f, 0.62f, -0.2f));
                g.Ball(raw, 0.075f, 0.15f, new(0.47f, 0.62f, 0.2f)); // the bolt's knob
                Barrel(black, 0.58f, 0.1f, 0.055f, 0.8f, 2.03f);
                Lathe(raw, 0.58f, 0, (0.1f, 0.9f), (0.185f, 0.9f), (0.185f, 1.66f), (0.165f, 1.68f), (0.165f, 0.92f));
                for (int k = 0; k < 6; k++) for (int i = 0; i < 3; i++) { int a = k * 60 + (i % 2) * 30; float f = 1.08f + i * 0.21f; g.Group(new(0, 0, a), () => g.Disc(hole, 0.045f, new(0, 0.188f, 0)), new(0, 0.58f, -f)); }
                Mid(black, 0.05f, 0.01f, (1.76f, 0.66f), (1.92f, 0.66f), (1.9f, 0.86f), (1.86f, 0.86f));
                Mid(black, 0.2f, 0.02f, Rect(-0.42f, -0.34f, 0.84f, 0.92f));
                Mid(black, 0.28f, 0.03f, (0.42f, 0.14f), (0.78f, 0.14f), (0.7f, -0.62f), (0.36f, -0.58f));
                Mid(raw, 0.32f, 0.02f, (0.34f, -0.55f), (0.72f, -0.59f), (0.71f, -0.67f), (0.33f, -0.63f));
                Box(raw, 0.38f, 0.84f, 0.02f, 0.14f, 0.36f);
                Slots(0.14f, 0.46f, 0.68f, -0.42f, 0.0f, 1, 0.0f);
                Grip(raw, wood, 0.4f, 0);
                Guard(black, 0.12f, 0.42f, 0.12f, -0.28f, 0.1f);
                Trigger(raw, 0.2f, 0.12f);
                g.Tube(raw, 0.02f, (0.19f, 0.8f, 0.5f), (0.21f, 0.81f, 0.7f), (0.18f, 0.8f, 0.9f));
                break;
            }
            case "line-rifle": // the plain service rifle: steel over polymer, a slotted handguard, a curved magazine
            {
                Mid(gunmetal, 0.46f, 0.035f, (-1.14f, 0.46f), (1.86f, 0.46f), (1.86f, 0.82f), (1.74f, 0.92f), (-0.92f, 0.92f), (-1.14f, 0.76f));
                Mid(polymer, 0.5f, 0.05f, g.Soft(0.08f, (-1.12f, 0.1f), (0.36f, 0.1f), (0.42f, -0.12f), (1.02f, -0.12f), (1.08f, 0.14f), (1.86f, 0.2f), (1.86f, 0.5f), (-1.12f, 0.5f)));
                On(hole, 0.222f, 0.236f, 0.002f, Rect(0.12f, 0.8f, 0.56f, 0.76f));
                On(gunmetal, 0.222f, 0.24f, 0.01f, Rect(0.2f, 0.74f, 0.59f, 0.73f));
                On(Paint("6b7552", "4a5239"), 0.225f, 0.262f, 0.015f, (0.08f, 0.5f), (0.84f, 0.5f), (0.84f, 0.55f), (0.08f, 0.55f));
                Both(Paint("6b7552", "4a5239"), 0.225f, 0.02f, 0.012f, g.Soft(0.04f, (-0.9f, 0.58f), (-0.08f, 0.58f), (-0.02f, 0.8f), (-0.84f, 0.8f)));
                g.Tube(black, 0.035f, (0.2f, 0.82f, 0.0f), (0.36f, 0.82f, 0.0f)); Box(black, -0.08f, 0.08f, 0.77f, 0.87f, 0.12f, 0.4f);
                foreach (float f in new[] { -0.98f, 0.42f, 1.0f }) Pin(gunmetal, f, 0.3f, 0.25f, 0.05f, 0.02f);
                Both(gunmetal, 0.25f, 0.03f, 0.012f, g.Soft(0.03f, (-0.62f, 0.34f), (-0.3f, 0.3f), (-0.3f, 0.36f), (-0.6f, 0.42f)));
                // the handguard: a shell with slots over the barrel
                Mid(polymer, 0.44f, 0.07f, (1.84f, 0.34f), (3.3f, 0.4f), (3.36f, 0.5f), (3.36f, 0.78f), (3.28f, 0.86f), (1.84f, 0.88f));
                Slots(0.22f, 1.98f, 3.24f, 0.5f, 0.76f, 7);
                Box(gunmetal, 3.3f, 3.42f, 0.42f, 0.84f, 0.4f);
                for (int i = 0; i < 6; i++) Box(rubber, 2.0f + i * 0.2f, 2.1f + i * 0.2f, 0.325f + i * 0.008f, 0.42f, 0.3f);
                Barrel(black, 0.64f, 0.085f, 0.045f, 1.8f, 4.46f);
                Lathe(gunmetal, 0.64f, 0, (0.08f, 3.52f), (0.13f, 3.52f), (0.13f, 3.78f), (0.08f, 3.78f));
                Mid(black, 0.07f, 0.015f, (3.56f, 0.72f), (3.74f, 0.72f), (3.68f, 1.04f), (3.62f, 1.04f));
                Lathe(black, 0.64f, 0, (0.08f, 4.06f), (0.125f, 4.08f), (0.125f, 4.43f), (0.105f, 4.46f), (0.05f, 4.46f));
                for (int k = 0; k < 4; k++) g.Group(new(0, 0, 45 + k * 90), () => Box(hole, 4.16f, 4.38f, 0.1f, 0.128f, 0.045f, 0f, 0.001f), new(0, 0.64f, 0));
                Rail(black, -0.9f, 1.7f, 0.91f);
                Mid(black, 0.26f, 0.03f, g.Soft(0.05f, (-0.82f, 1.0f), (-0.36f, 1.0f), (-0.36f, 1.1f), (-0.5f, 1.2f), (-0.82f, 1.2f)));
                Lathe(hole, 1.12f, 0, (0f, -0.83f), (0.045f, -0.83f), (0.045f, -0.826f), (0f, -0.826f));
                Mid(black, 0.3f, 0.035f, g.Soft(0.05f, (0.48f, -0.08f), (0.96f, -0.08f), (0.98f, -0.4f), (1.14f, -0.98f), (0.7f, -1.1f), (0.52f, -0.5f)));
                for (int i = 0; i < 3; i++) Both(polymer, 0.15f, 0.014f, 0.006f, (0.56f + i * 0.13f, -0.2f), (0.61f + i * 0.13f, -0.2f), (0.66f + i * 0.145f, -0.7f), (0.79f + i * 0.13f, -0.98f), (0.74f + i * 0.13f, -0.98f), (0.6f + i * 0.14f, -0.7f));
                Mid(gunmetal, 0.35f, 0.02f, (1.18f, -0.97f), (0.68f, -1.1f), (0.66f, -1.18f), (1.17f, -1.05f));
                // the stock: a cheek piece on a hollow frame
                Mid(polymer, 0.34f, 0.06f, g.Soft(0.09f, (-1.1f, 0.84f), (-1.1f, 0.24f), (-1.5f, 0.3f), (-3.1f, -0.26f), (-3.42f, -0.26f), (-3.42f, 0.86f), (-2.9f, 0.9f), (-1.7f, 0.88f)));
                Both(hole, 0.17f, 0.004f, 0.001f, g.Soft(0.07f, (-1.95f, 0.36f), (-3.05f, 0.02f), (-3.15f, 0.36f), (-3.05f, 0.44f), (-2.0f, 0.46f)));
                Mid(rubber, 0.36f, 0.04f, g.Soft(0.06f, (-1.8f, 0.84f), (-2.95f, 0.84f), (-2.9f, 0.95f), (-1.9f, 0.95f)));
                Butt(rubber, -3.4f, -0.3f, 0.9f, 0.36f);
                Pin(gunmetal, -1.4f, 0.55f, 0.17f, 0.06f, 0.015f);
                Grip(polymer, rubber, 0.38f, 1); Guard(polymer, 0.14f, 0.52f, 0.1f, -0.26f, 0.14f, 0.05f); Trigger(black, 0.26f, 0.12f);
                break;
            }
            case "pump-scattergun": // a round-backed receiver, a wooden stock, a grooved slide on the tube under the barrel
            {
                GunStuff stock = new("7b6547", "4f3f2a") { Edge = "b79d74", Streak = 1f, Grain = 1.4f, Bump = 0.12f, Rough = 0.55f };
                Mid(gunmetal, 0.5f, 0.09f, g.Soft(0.1f, (-0.91f, 0.2f), (1.49f, 0.2f), (1.49f, 0.94f), (1.2f, 1.02f), (-0.5f, 1.02f), (-0.91f, 0.8f)));
                On(hole, 0.244f, 0.254f, 0.002f, g.Soft(0.06f, Rect(0.1f, 0.92f, 0.62f, 0.86f)));
                On(Paint("a8322a", "6d1f1a"), 0.244f, 0.262f, 0.006f, Rect(0.3f, 0.86f, 0.67f, 0.81f));
                On(brass, 0.244f, 0.264f, 0.006f, Rect(0.14f, 0.3f, 0.66f, 0.82f));
                Mid(hole, 0.3f, 0.002f, Rect(0.42f, 1.28f, 0.192f, 0.21f));
                foreach (float f in new[] { -0.62f, 0.02f, 1.22f }) Pin(black, f, 0.36f, 0.25f, 0.05f, 0.012f);
                Both(black, 0.246f, 0.014f, 0.006f, g.Soft(0.03f, Rect(-0.5f, 0.0f, 0.66f, 0.7f)));
                Both(black, 0.246f, 0.014f, 0.006f, g.Soft(0.03f, Rect(-0.5f, 0.0f, 0.76f, 0.8f)));
                Barrel(black, 0.8f, 0.14f, 0.1f, 1.4f, 4.49f);
                Lathe(black, 0.46f, 0, (0f, 1.4f), (0.125f, 1.4f), (0.125f, 4.0f), (0.145f, 4.02f), (0.145f, 4.2f), (0.08f, 4.24f), (0f, 4.24f));
                Mid(gunmetal, 0.16f, 0.03f, g.Soft(0.05f, (3.72f, 0.34f), (3.88f, 0.34f), (3.88f, 0.92f), (3.72f, 0.92f)));
                Box(black, 1.45f, 4.38f, 0.99f, 1.03f, 0.09f, 0f, 0.006f);
                for (int i = 0; i < 9; i++) Box(black, 1.6f + i * 0.33f, 1.66f + i * 0.33f, 0.92f, 1.0f, 0.06f, 0f, 0.004f);
                g.Ball(brass, 0.04f, 0.08f, new(0, 1.05f, -4.32f));
                Lathe(stock, 0.46f, 0, (0.12f, 1.95f), (0.2f, 1.97f), (0.225f, 2.05f), (0.225f, 3.05f), (0.2f, 3.13f), (0.12f, 3.15f));
                for (int i = 0; i < 9; i++) Hoop(black, 0.46f, 0.226f, 0.014f, 2.13f + i * 0.105f);
                Both(gunmetal, 0.1f, 0.03f, 0.008f, Rect(1.4f, 2.05f, 0.52f, 0.58f));
                Mid(stock, 0.38f, 0.09f, g.Soft(0.12f, (-0.86f, 0.92f), (-0.86f, 0.24f), (-1.3f, 0.12f), (-1.6f, 0.18f), (-3.2f, -0.3f), (-3.2f, 0.78f), (-1.6f, 0.82f)));
                Butt(rubber, -3.18f, -0.33f, 0.8f, 0.4f);
                Mid(gunmetal, 0.44f, 0.05f, g.Soft(0.06f, (-0.84f, 0.92f), (-0.84f, 0.24f), (-1.0f, 0.2f), (-1.0f, 0.9f)));
                Grip(black, stock, 0.36f, 0); Guard(black, 0.14f, 0.56f, 0.2f, -0.24f, 0.13f); Trigger(gunmetal, 0.26f, 0.2f);
                for (int i = 0; i < 4; i++) { float f = -0.72f + i * 0.2f; g.Rod(Paint("a8322a", "6d1f1a"), 0.075f, 0.32f, new(-0.33f, 0.62f, -f)); g.Rod(brass, 0.082f, 0.1f, new(-0.33f, 0.44f, -f)); } Plate(hide, -0.42f, -0.25f, 0.02f, Rect(-0.84f, 0.02f, 0.52f, 0.66f));
                break;
            }
            case "break-launcher": // a fat rifled barrel hinged under the frame, a ladder sight on its left, a wire-frame stock
            {
                GunStuff olive = Paint("5d6b48", "3f4a31");
                Mid(gunmetal, 0.56f, 0.05f, g.Soft(0.07f, (-0.76f, 0.16f), (1.3f, 0.16f), (1.42f, 0.34f), (1.2f, 0.44f), (0.62f, 0.5f), (0.56f, 1.16f), (0.1f, 1.24f), (-0.76f, 0.9f)));
                Lathe(olive, 0.8f, 0, (0f, 0.6f), (0.4f, 0.6f), (0.43f, 0.64f), (0.43f, 1.0f), (0.36f, 1.1f), (0.36f, 3.1f), (0.42f, 3.16f), (0.42f, 3.4f), (0.39f, 3.44f), (0.27f, 3.44f), (0.26f, 2.6f));
                Lathe(hole, 0.8f, 0, (0f, 2.8f), (0.262f, 2.8f), (0.262f, 2.81f), (0f, 2.82f));
                for (int k = 0; k < 8; k++) { float a = k * MathF.Tau / 8; g.Tube(black, 0.022f, (0.262f * MathF.Cos(a), 0.8f + 0.262f * MathF.Sin(a), 3.42f), (0.262f * MathF.Cos(a + 0.3f), 0.8f + 0.262f * MathF.Sin(a + 0.3f), 3.0f)); }
                for (int i = 0; i < 3; i++) Hoop(black, 0.8f, 0.36f, 0.03f, 1.3f + i * 0.13f);
                Pin(black, 1.2f, 0.3f, 0.28f, 0.12f, 0.04f);
                Mid(gunmetal, 0.3f, 0.03f, g.Soft(0.05f, (1.02f, 0.3f), (1.4f, 0.26f), (1.5f, 0.5f), (1.02f, 0.5f)));
                Pin(black, -0.5f, 0.36f, 0.28f, 0.05f, 0.012f);
                Pin(black, 0.3f, 0.36f, 0.28f, 0.05f, 0.012f);
                g.Tube(black, 0.045f, (0.18f, 1.18f, 0.25f), (0.2f, 1.3f, 0.05f), (0.3f, 1.34f, -0.12f));
                g.Ball(black, 0.08f, 0.16f, new(0.31f, 1.34f, 0.14f));
                Lathe(polymer, 0.8f, 0, (0.36f, 1.75f), (0.41f, 1.78f), (0.41f, 2.75f), (0.36f, 2.78f));
                for (int k = 0; k < 14; k++) g.Group(new(0, 0, k * 360f / 14f), () => Box(rubber, 1.84f, 2.7f, 0.4f, 0.435f, 0.07f, 0f, 0.012f), new(0, 0.8f, 0));
                Plate(black, -0.5f, -0.44f, 0.012f, g.Soft(0.04f, Rect(1.0f, 1.12f, 0.95f, 1.62f)));
                Plate(black, -0.66f, -0.6f, 0.012f, g.Soft(0.04f, Rect(1.0f, 1.12f, 0.95f, 1.62f)));
                for (int i = 0; i < 6; i++) Box(black, 1.03f, 1.09f, 0.98f + i * 0.115f, 1.01f + i * 0.115f, 0.2f, -0.55f, 0.004f);
                Box(gunmetal, 0.88f, 1.2f, 0.82f, 0.96f, 0.36f, -0.52f);
                Box(Lamp("ff5a3a"), 1.02f, 1.1f, 1.58f, 1.66f, 0.05f, -0.55f, 0.01f); Box(black, 3.18f, 3.36f, 1.2f, 1.36f, 0.06f, 0f, 0.01f);
                SkeletonStock(gunmetal, rubber, -0.74f, 0.78f, 0.86f);
                Grip(polymer, rubber, 0.4f, 1);
                Guard(black, 0.14f, 0.6f, 0.16f, -0.28f, 0.14f);
                Trigger(gunmetal, 0.28f, 0.17f);
                break;
            }
            case "shoulder-tube": // a tube open at both ends: a flared vent behind, a rocket's nose in its mouth, pad, foregrip, sight on the left
            {
                GunStuff olive = Paint("65714a", "464f33");
                Lathe(olive, 0.9f, 0, (0.4f, -1.5f), (0.43f, -1.5f), (0.45f, -1.42f), (0.45f, 6.2f), (0.4f, 6.2f), (0.4f, 5.6f));
                Lathe(black, 0.9f, 0, (0.4f, 6.1f), (0.5f, 6.12f), (0.53f, 6.2f), (0.53f, 6.86f), (0.49f, 6.94f), (0.42f, 6.94f), (0.4f, 6.2f));
                Lathe(black, 0.9f, 0, (0.41f, -2.5f), (0.62f, -2.5f), (0.62f, -2.42f), (0.45f, -1.6f), (0.47f, -1.5f), (0.47f, -1.3f), (0.44f, -1.28f));
                Lathe(hole, 0.9f, 0, (0.42f, -1.6f), (0.6f, -2.49f));
                Lathe(hole, 0.9f, 0, (0f, -1.62f), (0.44f, -1.62f), (0.44f, -1.6f), (0f, -1.6f));
                Lathe(Paint("b2382a", "7a231a"), 0.9f, 0, (0f, 5.9f), (0.36f, 5.9f), (0.36f, 6.2f), (0.3f, 6.45f), (0.18f, 6.7f), (0.06f, 6.84f), (0f, 6.86f));
                Lathe(brass, 0.9f, 0, (0.06f, 6.8f), (0.075f, 6.82f), (0.05f, 6.92f), (0f, 6.94f));
                foreach (float f in new[] { -0.9f, 2.5f, 5.0f }) { Lathe(black, 0.9f, 0, (0.44f, f - 0.1f), (0.49f, f - 0.09f), (0.49f, f + 0.09f), (0.44f, f + 0.1f)); Box(gunmetal, f - 0.08f, f + 0.08f, 1.32f, 1.5f, 0.16f); Pin(black, f, 1.45f, 0.08f, 0.04f, 0.03f, false); }
                foreach (float f in new[] { 4.4f, 4.56f }) Lathe(Paint("d8a81e", "a07a10"), 0.9f, 0, (0.445f, f), (0.456f, f), (0.456f, f + 0.08f), (0.445f, f + 0.08f));
                Mid(gunmetal, 0.36f, 0.05f, g.Soft(0.07f, (-0.6f, 0.1f), (1.4f, 0.1f), (1.6f, 0.52f), (-0.9f, 0.52f)));
                foreach (float f in new[] { -0.5f, 0.6f, 1.3f }) Pin(black, f, 0.3f, 0.18f, 0.05f, 0.012f);
                On(Lamp("ff5a3a"), 0.175f, 0.196f, 0.006f, Rect(0.86f, 0.98f, 0.26f, 0.38f));
                Mid(rubber, 0.62f, 0.05f, g.Soft(0.12f, (-2.0f, 0.56f), (-0.92f, 0.56f), (-0.96f, 0.18f), (-1.45f, 0.32f), (-2.0f, 0.12f)));
                Mid(polymer, 0.3f, 0.06f, g.Soft(0.09f, (2.5f, 0.52f), (3.0f, 0.52f), (2.92f, -0.1f), (2.98f, -0.46f), (2.6f, -0.46f), (2.62f, -0.1f)));
                for (int i = 0; i < 4; i++) Both(rubber, 0.15f, 0.014f, 0.006f, Rect(2.66f, 2.88f, -0.36f + i * 0.13f, -0.3f + i * 0.13f));
                g.Tube(black, 0.05f, (0, 1.38f, 1.0f), (0, 1.72f, 1.05f), (0, 1.72f, 2.2f), (0, 1.38f, 2.25f));
                Lathe(rubber, 1.72f, 0, (0.05f, 1.25f), (0.075f, 1.27f), (0.075f, 2.0f), (0.05f, 2.02f));
                Plate(polymer, -0.86f, -0.56f, 0.05f, g.Soft(0.07f, (0.6f, 0.86f), (1.5f, 0.86f), (1.56f, 1.02f), (1.5f, 1.3f), (0.6f, 1.24f)));
                Box(gunmetal, 0.86f, 1.2f, 0.94f, 1.1f, 0.3f, -0.5f);
                Lathe(rubber, 1.06f, -0.71f, (0.04f, 0.4f), (0.13f, 0.38f), (0.11f, 0.6f));
                Plate(Lamp("ff7a4a"), -0.8f, -0.62f, 0.01f, Rect(1.51f, 1.565f, 0.96f, 1.16f));
                Grip(polymer, rubber, 0.38f, 1); Guard(black, 0.14f, 0.58f, 0.1f, -0.28f, 0.14f); Trigger(black, 0.28f, 0.12f);
                break;
            }
            case "prox-mine": // a pressed pan bolted shut, a caged red eye, three folding feet, a lifting tab
            {
                g.Group(Vector3.Zero, () =>
                {
                    g.Turned(Paint("5b646c", "3b434a"), (0f, -0.18f), (0.5f, -0.18f), (0.6f, -0.1f), (0.64f, 0.02f), (0.64f, 0.1f), (0.58f, 0.16f), (0.46f, 0.2f), (0.44f, 0.25f), (0.3f, 0.27f), (0.28f, 0.22f), (0f, 0.22f));
                    g.Turned(black, (0.62f, -0.03f), (0.69f, -0.02f), (0.69f, 0.05f), (0.62f, 0.06f));
                    g.Turned(Paint("d8a81e", "a07a10"), (0.448f, 0.2f), (0.458f, 0.2f), (0.446f, 0.256f), (0.43f, 0.256f));
                    for (int k = 0; k < 12; k++) { float a = k * MathF.Tau / 12; g.Rod(trim, 0.03f, 0.05f, new(0.555f * MathF.Cos(a), 0.18f, 0.555f * MathF.Sin(a)), new(0, k * 17, 0)); }
                    for (int k = 0; k < 12; k++) g.Group(new(0, k * 30 + 15, 0), () => Block(black, 0.06f, 0.14f, 0.12f, 0.015f, new(0.63f, 0.015f, 0)));
                    g.Ball(Lamp("ff2a1a"), 0.17f, 0.3f, new(0, 0.22f, 0));
                    for (int k = 0; k < 4; k++) g.Group(new(0, k * 45, 0), () => g.Swept(black, Enumerable.Range(0, 2 * fine + 1).Select(i => { float a = MathF.PI * i / (2 * fine); return new Vector3(0.24f * MathF.Cos(a), 0.2f + 0.24f * MathF.Sin(a), 0); }).ToArray(), 0.03f, 0.03f, 0.006f, Vector3.Zero));
                    g.Rod(black, 0.05f, 0.03f, new(0, 0.445f, 0));
                    for (int k = 0; k < 3; k++) g.Group(new(0, k * 120 + 40, 0), () => { g.Slab(gunmetal, g.Soft(0.03f, (0.42f, -0.1f), (0.74f, -0.06f), (0.86f, -0.24f), (0.8f, -0.26f), (0.7f, -0.13f), (0.42f, -0.17f)), -0.06f, 0.06f, 0.012f); g.Rod(rubber, 0.07f, 0.03f, new(0, -0.265f, -0.83f)); });
                    g.Group(new(0, -50, 0), () => g.Tube(trim, 0.022f, (-0.12f, 0.2f, 0.5f), (-0.12f, 0.24f, 0.8f), (0.12f, 0.24f, 0.8f), (0.12f, 0.2f, 0.5f)));
                });
                break;
            }
            case "stage-rifle": // two long rails with a coil hoop for each stage of its charge, a pale shell, a scope
            {
                GunStuff glow = Lamp("5ad8ff");
                Mid(core, 0.38f, 0.04f, g.Soft(0.07f, (-1.14f, 0.16f), (1.86f, 0.16f), (1.86f, 0.84f), (-1.14f, 0.84f)));
                Mid(shell, 0.52f, 0.1f, g.Soft(0.2f, (-1.3f, 0.4f), (-0.3f, 0.34f), (0.3f, 0.46f), (1.7f, 0.42f), (2.3f, 0.5f), (2.3f, 0.7f), (1.7f, 0.98f), (-0.9f, 1.0f), (-1.3f, 0.8f)));
                Both(glow, 0.258f, 0.008f, 0.002f, (-0.8f, 0.68f), (0.5f, 0.68f), (0.62f, 0.62f), (1.7f, 0.62f), (1.7f, 0.645f), (0.63f, 0.645f), (0.51f, 0.705f), (-0.8f, 0.705f));
                Slots(0.256f, 0.9f, 1.6f, 0.72f, 0.88f, 5, 0.04f, core);
                foreach (float y in new[] { 0.42f, 0.74f }) Mid(trim, 0.1f, 0.018f, (1.8f, y - 0.05f), (5.9f, y - 0.035f), (6.06f, y), (5.9f, y + 0.035f), (1.8f, y + 0.05f));
                Lathe(core, 0.58f, 0, (0f, 1.8f), (0.075f, 1.8f), (0.075f, 5.9f), (0.045f, 5.94f), (0.04f, 5.6f));
                for (int i = 0; i < 4; i++) { float f = 2.62f + i * 0.87f; Lathe(core, 0.58f, 0, (0.08f, f - 0.13f), (0.26f, f - 0.12f), (0.29f, f - 0.07f), (0.29f, f + 0.07f), (0.26f, f + 0.12f), (0.08f, f + 0.13f)); g.Stage(i, () => Hoop(glow, 0.58f, 0.285f, 0.028f, f)); Box(trim, f - 0.05f, f + 0.05f, 0.22f, 0.34f, 0.12f); for (int k = 0; k < 6; k++) g.Group(new(0, 0, k * 60 + 30), () => g.Rod(brass, 0.016f, 0.27f, new(0, 0.22f, -f), new(90, 0, 0)), new(0, 0.58f, 0)); }
                Lathe(core, 0.58f, 0, (0.06f, 5.78f), (0.21f, 5.8f), (0.23f, 5.85f), (0.23f, 6.0f), (0.2f, 6.06f), (0.09f, 6.06f), (0.08f, 5.8f));
                Hoop(glow, 0.58f, 0.1f, 0.016f, 6.06f);
                Box(trim, 2.4f, 5.6f, 0.18f, 0.24f, 0.06f, 0f, 0.012f);
                Scope(-0.7f, 1.1f, 1.3f, "4ab0ff");
                Rail(core, -0.6f, 1.0f, 0.97f);
                Cell(glow, 0.78f, 0.24f, 0.34f);
                SkeletonStock(trim, rubber, -1.14f, 0.7f, 0.86f);
                Grip(core, shell, 0.38f, 2);
                Guard(core, 0.14f, 0.5f, 0.17f, -0.26f, 0.13f);
                Trigger(trim, 0.27f, 0.18f);
                break;
            }
            case "fork-gun": // a stack of ceramic discs, then three bent prongs with bright tips; its coil shows in the side
            {
                GunStuff glow = Lamp("8ab8ff"), clay = new("ede8dc", "cfc8b8") { Edge = "ffffff", Bump = 0.03f, Rough = 0.25f };
                Mid(core, 0.42f, 0.05f, g.Soft(0.08f, (-0.91f, 0.14f), (1.49f, 0.14f), (1.49f, 0.9f), (-0.91f, 0.9f)));
                Mid(shell, 0.58f, 0.12f, g.Soft(0.22f, (-1.1f, 0.44f), (-0.5f, 0.36f), (1.4f, 0.36f), (1.62f, 0.5f), (1.62f, 0.86f), (1.3f, 1.02f), (-0.6f, 1.08f), (-1.1f, 0.88f)));
                Both(hole, 0.288f, 0.006f, 0.002f, g.Soft(0.08f, Rect(0.1f, 1.16f, 0.5f, 0.86f)));
                foreach (float s in new[] { -1f, 1f }) { for (int i = 0; i < 9; i++) g.Tube(copper, 0.03f, (s * 0.27f, 0.54f, 0.2f + i * 0.105f), (s * 0.31f, 0.68f, 0.21f + i * 0.105f), (s * 0.27f, 0.82f, 0.22f + i * 0.105f)); g.Tube(glow, 0.018f, (s * 0.29f, 0.68f, 0.12f), (s * 0.29f, 0.68f, 1.14f)); }
                Both(trim, 0.286f, 0.02f, 0.01f, g.Soft(0.03f, Rect(0.06f, 1.2f, 0.87f, 0.91f)));
                Both(trim, 0.286f, 0.02f, 0.01f, g.Soft(0.03f, Rect(0.06f, 1.2f, 0.45f, 0.49f)));
                Lathe(core, 0.66f, 0, (0f, 1.5f), (0.2f, 1.5f), (0.2f, 2.9f), (0f, 2.9f));
                for (int i = 0; i < 5; i++) { float f = 1.68f + i * 0.2f, r = 0.36f - i * 0.018f; Lathe(clay, 0.66f, 0, (0.19f, f), (r - 0.03f, f + 0.02f), (r, f + 0.06f), (r - 0.03f, f + 0.1f), (0.19f, f + 0.15f)); }
                Lathe(trim, 0.66f, 0, (0.19f, 2.7f), (0.36f, 2.72f), (0.39f, 2.78f), (0.39f, 2.96f), (0.35f, 3.02f), (0f, 3.02f));
                for (int k = 0; k < 3; k++) g.Group(new(0, 0, k * 120), () => { g.Tube(core, 0.045f, (0, 0.3f, 2.9f), (0, 0.44f, 3.15f), (0, 0.42f, 3.5f), (0, 0.27f, 3.78f)); Lathe(clay, 0.3f, 0, (0.05f, 2.98f), (0.09f, 3.0f), (0.09f, 3.08f), (0.05f, 3.1f)); g.Ball(glow, 0.075f, 0.15f, new(0, 0.255f, -3.8f)); }, new(0, 0.66f, 0));
                g.Ball(glow, 0.09f, 0.18f, new(0, 0.66f, -3.04f));
                Mid(trim, 0.16f, 0.03f, g.Soft(0.06f, (-0.7f, 1.0f), (0.9f, 1.0f), (0.8f, 1.12f), (-0.6f, 1.14f)));
                Box(glow, -0.52f, -0.44f, 1.14f, 1.2f, 0.1f, 0f, 0.012f);
                g.Tube(rubber, 0.035f, (0.2f, 0.24f, 0.2f), (0.32f, 0.2f, 0.7f), (0.3f, 0.3f, 1.3f), (0.16f, 0.52f, 1.62f));
                Mid(core, 0.3f, 0.06f, g.Soft(0.1f, (-0.88f, 0.8f), (-0.88f, 0.24f), (-1.4f, 0.36f), (-1.4f, 0.74f)));
                Butt(rubber, -1.38f, 0.3f, 0.8f, 0.34f);
                Cell(glow, 0.8f, 0.22f, 0.36f);
                Grip(core, shell, 0.38f, 2);
                Guard(core, 0.14f, 0.5f, 0.15f, -0.27f, 0.13f);
                Trigger(trim, 0.27f, 0.16f);
                break;
            }
            case "bend-rounds": // short and quick: a sensor eye on a yoke, steering coils round the muzzle, the count of rounds lit in the magazine
            {
                GunStuff glow = Lamp("9cff7a");
                Mid(core, 0.38f, 0.04f, g.Soft(0.06f, (-0.99f, 0.14f), (1.61f, 0.14f), (1.61f, 0.8f), (-0.99f, 0.8f)));
                Mid(shell, 0.5f, 0.09f, (-1.14f, 0.5f), (-0.2f, 0.36f), (0.4f, 0.52f), (1.1f, 0.32f), (2.0f, 0.4f), (2.1f, 0.62f), (1.7f, 0.92f), (0.2f, 0.98f), (-0.9f, 0.94f), (-1.14f, 0.8f));
                Both(core, 0.246f, 0.012f, 0.005f, (-0.7f, 0.66f), (0.3f, 0.66f), (0.42f, 0.8f), (-0.6f, 0.82f));
                Slots(0.262f, -0.5f, 0.2f, 0.69f, 0.78f, 4, 0.03f, glow);
                Slots(0.248f, 1.0f, 1.8f, 0.48f, 0.7f, 5, -0.05f, core);
                Barrel(core, 0.58f, 0.1f, 0.05f, 1.6f, 3.61f);
                Lathe(trim, 0.58f, 0, (0.09f, 2.05f), (0.17f, 2.07f), (0.17f, 2.3f), (0.12f, 2.42f), (0.1f, 2.44f));
                for (int i = 0; i < 3; i++) { float f = 2.78f + i * 0.24f; Lathe(core, 0.58f, 0, (0.09f, f - 0.07f), (0.2f, f - 0.06f), (0.2f, f + 0.06f), (0.09f, f + 0.07f)); Hoop(glow, 0.58f, 0.2f, 0.016f, f); }
                for (int k = 0; k < 3; k++) g.Group(new(0, 0, k * 120 + 60), () => Mid(trim, 0.05f, 0.012f, (2.62f, 0.17f), (3.4f, 0.17f), (3.46f, 0.24f), (3.3f, 0.29f), (2.7f, 0.25f)), new(0, 0.58f, 0));
                Mid(trim, 0.34f, 0.03f, g.Soft(0.05f, (0.5f, 0.94f), (1.1f, 0.94f), (0.98f, 1.06f), (0.62f, 1.06f)));
                Both(core, 0.15f, 0.05f, 0.012f, g.Soft(0.05f, (0.66f, 1.02f), (0.94f, 1.02f), (0.88f, 1.34f), (0.72f, 1.34f)));
                g.Ball(core, 0.155f, 0.31f, new(0, 1.26f, -0.8f));
                Lathe(glow, 1.26f, 0, (0f, 0.9f), (0.085f, 0.9f), (0.075f, 0.95f), (0f, 0.965f));
                Hoop(trim, 1.26f, 0.1f, 0.02f, 0.92f);
                Mid(core, 0.28f, 0.03f, g.Soft(0.05f, (0.5f, 0.2f), (0.94f, 0.2f), (0.98f, -0.74f), (0.54f, -0.7f)));
                for (int i = 0; i < 6; i++) Both(i < 5 ? glow : hole, 0.14f, 0.01f, 0.003f, Rect(0.66f, 0.84f, -0.56f + i * 0.11f, -0.5f + i * 0.11f));
                Mid(trim, 0.32f, 0.02f, (0.5f, -0.67f), (1.0f, -0.71f), (1.0f, -0.8f), (0.5f, -0.76f));
                SkeletonStock(trim, rubber, -0.98f, 0.74f, 0.8f);
                Grip(core, shell, 0.37f, 2);
                Guard(core, 0.14f, 0.46f, 0.15f, -0.26f, 0.13f);
                Trigger(trim, 0.25f, 0.16f);
                break;
            }
            case "pressure-thrower": // twin red bottles slung under a pipe frame, a gauge, a holed heat sleeve, a flared nozzle with its small blue flame
            {
                Mid(raw, 0.44f, 0.035f, (-0.84f, 0.2f), (1.36f, 0.2f), (1.36f, 0.86f), (1.2f, 0.98f), (-0.7f, 0.98f), (-0.84f, 0.84f));
                Both(black, 0.22f, 0.02f, 0.01f, Rect(-0.6f, 0.3f, 0.34f, 0.84f));
                foreach (var (f, y) in new[] { (-0.52f, 0.42f), (0.22f, 0.42f), (-0.52f, 0.76f), (0.22f, 0.76f), (1.2f, 0.36f), (1.2f, 0.78f) }) Pin(raw, f, y, f < 1f ? 0.24f : 0.22f, 0.04f, 0.02f, false);
                Lathe(black, 0.67f, 0, (0f, 1.3f), (0.1f, 1.3f), (0.1f, 4.1f), (0f, 4.1f));
                Lathe(raw, 0.67f, 0, (0.1f, 1.7f), (0.22f, 1.72f), (0.22f, 3.6f), (0.1f, 3.62f));
                for (int k = 0; k < 8; k++) for (int i = 0; i < 7; i++) { int a = k * 45 + (i % 2) * 22; float f = 1.9f + i * 0.25f; g.Group(new(0, 0, a), () => g.Disc(hole, 0.055f, new(0, 0.223f, 0)), new(0, 0.67f, -f)); }
                Lathe(raw, 0.67f, 0, (0.1f, 3.8f), (0.14f, 3.82f), (0.15f, 4.0f), (0.28f, 4.54f), (0.26f, 4.56f), (0.13f, 4.1f));
                Lathe(hole, 0.67f, 0, (0f, 4.1f), (0.14f, 4.1f), (0.255f, 4.55f));
                for (int k = 0; k < 6; k++) g.Group(new(0, 0, k * 60), () => Mid(black, 0.03f, 0.008f, (3.9f, 0.13f), (4.45f, 0.24f), (4.35f, 0.29f), (3.95f, 0.2f)), new(0, 0.67f, 0));
                Lathe(brass, 0.32f, 0, (0f, 3.6f), (0.05f, 3.6f), (0.05f, 4.3f), (0.07f, 4.32f), (0.07f, 4.46f), (0.03f, 4.5f), (0f, 4.5f));
                Lathe(Lamp("4aa8ff"), 0.32f, 0, (0f, 4.48f), (0.05f, 4.52f), (0.055f, 4.58f), (0.03f, 4.7f), (0f, 4.8f));
                Box(raw, 3.68f, 3.8f, 0.28f, 0.6f, 0.08f);
                g.Tube(copper, 0.022f, (0, 0.32f, 3.62f), (0, 0.26f, 3.0f), (0, 0.34f, 1.9f), (0.0f, 0.4f, 1.3f));
                foreach (float s in new[] { -1f, 1f }) { Lathe(tankRed, -0.1f, s * 0.33f, (0f, 0.62f), (0.12f, 0.64f), (0.24f, 0.74f), (0.28f, 0.88f), (0.28f, 2.3f), (0.24f, 2.46f), (0.12f, 2.56f), (0f, 2.58f)); foreach (float f in new[] { 1.05f, 2.05f }) Lathe(black, -0.1f, s * 0.33f, (0.27f, f), (0.3f, f + 0.01f), (0.3f, f + 0.12f), (0.27f, f + 0.13f)); Lathe(brass, -0.1f, s * 0.33f, (0.05f, 2.5f), (0.09f, 2.56f), (0.09f, 2.7f), (0.05f, 2.72f), (0f, 2.72f)); g.Tube(rubber, 0.035f, (s * 0.33f, -0.1f, 2.7f), (s * 0.33f, 0.0f, 2.95f), (s * 0.15f, 0.2f, 2.9f), (0, 0.5f, 2.6f)); Lathe(Paint("d8a81e", "a07a10"), -0.1f, s * 0.33f, (0.276f, 1.5f), (0.284f, 1.5f), (0.284f, 1.62f), (0.276f, 1.62f)); }
                Mid(raw, 0.12f, 0.02f, Rect(1.06f, 1.18f, -0.1f, 0.24f)); Mid(raw, 0.12f, 0.02f, Rect(2.06f, 2.18f, -0.1f, 0.5f));
                g.Group(new(0, 0, -90), () => { g.Turned(brass, (0f, 0f), (0.15f, 0f), (0.17f, 0.03f), (0.17f, 0.08f), (0.14f, 0.1f), (0.13f, 0.08f), (0f, 0.08f)); g.Rod(new GunStuff("efeadb", "dcd5c2") { Bump = 0f }, 0.13f, 0.01f, new(0, 0.083f, 0)); g.Group(new(0, 40, 0), () => Block(Paint("c0281c", "8a1a12"), 0.018f, 0.012f, 0.16f, 0f, new(0, 0.092f, 0.03f))); }, new(0.23f, 0.6f, -0.82f));
                g.Group(Vector3.Zero, () => g.Turned(brass, (0.03f, 0f), (0.05f, 0.1f)), new(0, 0.97f, -0.9f));
                g.Ring(tankRed, 0.135f, 0.025f, new(0, 1.1f, -0.9f), null, true);
                for (int k = 0; k < 2; k++) Block(tankRed, 0.26f, 0.03f, 0.03f, 0.006f, new(0, 1.1f, -0.9f), new(0, 45 + k * 90, 0));
                Mid(wood, 0.32f, 0.06f, g.Soft(0.09f, (1.5f, 0.42f), (1.9f, 0.42f), (1.84f, 0.1f), (1.56f, 0.1f)));
                Grip(raw, wood, 0.4f, 0);
                Guard(black, 0.14f, 0.56f, 0.2f, -0.26f, 0.11f);
                Trigger(raw, 0.27f, 0.2f);
                Mid(raw, 0.3f, 0.04f, g.Soft(0.06f, (-0.82f, 0.86f), (-0.82f, 0.3f), (-1.1f, 0.36f), (-1.1f, 0.8f)));
                break;
            }
            case "ball-musket": // one long piece of wood under an eight-sided barrel, brass bands, a cocked hammer on the lock plate
            {
                GunStuff pale = new("8a5c36", "553419") { Edge = "c4935f", Streak = 1f, Grain = 1.4f, Bump = 0.14f, Rough = 0.5f };
                Mid(pale, 0.36f, 0.08f, g.Soft(0.1f, (4.7f, 0.42f), (4.7f, 0.66f), (0.2f, 0.66f), (-0.5f, 0.76f), (-0.95f, 0.56f), (-1.5f, 0.62f), (-3.15f, 0.42f), (-3.15f, -0.72f), (-1.5f, 0.02f), (-0.7f, 0.08f), (0.4f, 0.1f), (1.3f, 0.2f), (2.0f, 0.34f)));
                Mid(brass, 0.4f, 0.04f, g.Soft(0.05f, (-3.08f, 0.46f), (-3.08f, -0.76f), (-3.24f, -0.78f), (-3.2f, -0.2f), (-3.24f, 0.46f)));
                g.Group(Vector3.Zero, () => Eight(black, 0.19f, 0.15f, 5.1f), new(0, 0.76f, -2.85f));
                Lathe(black, 0.76f, 0, (0.12f, 5.3f), (0.17f, 5.32f), (0.17f, 5.42f), (0.15f, 5.44f), (0.1f, 5.44f), (0.09f, 5.0f));
                Lathe(hole, 0.76f, 0, (0f, 5.1f), (0.1f, 5.1f), (0.1f, 5.11f), (0f, 5.12f));
                foreach (float f in new[] { 1.7f, 3.1f, 4.55f }) { Mid(brass, 0.42f, 0.03f, g.Soft(0.12f, (f - 0.07f, 0.3f), (f + 0.07f, 0.3f), (f + 0.07f, 0.96f), (f - 0.07f, 0.96f))); }
                Lathe(wood, 0.36f, 0, (0f, 1.8f), (0.045f, 1.8f), (0.045f, 5.0f), (0.07f, 5.06f), (0.07f, 5.2f), (0f, 5.2f));
                Box(brass, 5.14f, 5.22f, 0.9f, 1.02f, 0.05f, 0f, 0.01f);
                Mid(black, 0.2f, 0.02f, (0.5f, 0.9f), (0.8f, 0.9f), (0.56f, 1.04f), (0.5f, 1.04f));
                On(raw, 0.17f, 0.23f, 0.02f, g.Soft(0.1f, (-0.75f, 0.46f), (-0.4f, 0.28f), (0.62f, 0.34f), (0.72f, 0.5f), (0.4f, 0.66f), (-0.5f, 0.62f)));
                Pin(brass, -0.5f, 0.47f, 0.225f, 0.04f, 0.012f);
                Pin(brass, 0.5f, 0.47f, 0.225f, 0.04f, 0.012f);
                Plate(raw, 0.23f, 0.32f, 0.025f, g.Soft(0.05f, (-0.16f, 0.42f), (0.02f, 0.42f), (0.04f, 0.7f), (-0.06f, 0.92f), (0.02f, 1.08f), (0.16f, 1.12f), (0.16f, 1.24f), (-0.08f, 1.22f), (-0.24f, 1.32f), (-0.32f, 1.26f), (-0.16f, 1.02f), (-0.2f, 0.7f)));
                g.Rod(brass, 0.06f, 0.05f, new(0.34f, 0.5f, 0.07f), new(0, 0, 90));
                g.Tube(raw, 0.05f, (0.12f, 0.8f, 0.24f), (0.27f, 0.86f, 0.22f));
                Plate(raw, 0.2f, 0.33f, 0.02f, g.Soft(0.04f, (0.18f, 0.72f), (0.42f, 0.72f), (0.42f, 0.8f), (0.18f, 0.8f)));
                Guard(brass, 0.02f, 0.62f, 0.12f, -0.24f, 0.16f, 0.05f);
                Trigger(raw, 0.24f, 0.14f);
                Mid(pale, 0.3f, 0.08f, g.Soft(0.1f, (0.0f, 0.14f), (-0.12f, -0.4f), (-0.3f, -0.72f), (-0.56f, -0.62f), (-0.42f, -0.2f), (-0.72f, 0.12f)));
                break;
            }
            case "crank-crossbow": // a steel bow across a wooden tiller, its string back on the nut, a toothed wheel and crank, a foot stirrup
            {
                Mid(wood, 0.36f, 0.06f, g.Soft(0.09f, (3.5f, 0.36f), (3.5f, 0.7f), (-0.4f, 0.74f), (-0.9f, 0.7f), (-3.0f, 0.62f), (-3.0f, -0.3f), (-1.3f, 0.14f), (-0.4f, 0.14f), (1.4f, 0.22f)));
                Butt(hide, -2.98f, -0.32f, 0.64f, 0.38f);
                Mid(black, 0.12f, 0.02f, Rect(0.2f, 3.5f, 0.69f, 0.75f));
                Both(wood, 0.075f, 0.06f, 0.015f, Rect(0.2f, 3.5f, 0.7f, 0.8f));
                foreach (float s in new[] { -1f, 1f }) { var arm = Enumerable.Range(0, 2 * fine + 1).Select(i => { float t = i / (2f * fine); return new Vector3(3.3f - 1.5f * t * t, s * 2.5f * t, 0); }).ToArray(); g.Swept(black, arm, 0.1f, 0.24f, 0.03f, new(0, 0.52f, 0), new(-90, 90, 0)); }
                Mid(black, 0.5f, 0.04f, g.Soft(0.06f, (3.12f, 0.3f), (3.42f, 0.3f), (3.42f, 0.74f), (3.12f, 0.74f)));
                foreach (float y in new[] { 0.4f, 0.64f }) Pin(raw, 3.27f, y, 0.25f, 0.05f, 0.03f, false);
                
                foreach (float s in new[] { -1f, 1f }) { g.Tube(cord, 0.03f, (s * 2.46f, 0.52f, 1.83f), (0, 0.84f, 0.5f)); g.Ball(raw, 0.07f, 0.14f, new(s * 2.48f, 0.52f, -1.82f)); }
                Lathe(shaft, 0.84f, 0, (0f, 0.5f), (0.05f, 0.5f), (0.05f, 3.4f), (0f, 3.4f));
                Mid(raw, 0.05f, 0.012f, (3.36f, 0.84f), (3.44f, 0.98f), (3.86f, 0.84f), (3.44f, 0.7f));
                Lathe(raw, 0.84f, 0, (0.05f, 3.3f), (0.065f, 3.32f), (0.065f, 3.44f), (0.03f, 3.5f));
                foreach (float s in new[] { -1f, 1f }) g.Group(new(0, 0, s * 70), () => Mid(Paint("b2382a", "7a231a"), 0.016f, 0.004f, (0.62f, 0.04f), (1.2f, 0.04f), (1.0f, 0.16f), (0.64f, 0.16f)), new(0, 0.84f, 0));
                g.Rod(brass, 0.12f, 0.2f, new(0, 0.74f, -0.46f), new(0, 0, 90));
                g.Tube(black, 0.05f, (-0.28f, 0.42f, 3.42f), (-0.3f, 0.42f, 3.9f), (0.3f, 0.42f, 3.9f), (0.28f, 0.42f, 3.42f));
                g.Group(new(0, 0, -90), () => { Vector3[] teeth = Enumerable.Range(0, 64).Select(i => { float a = MathF.Tau * (i + 0.5f) / 64, r = i % 4 < 2 ? 0.36f : 0.3f; return new Vector3(MathF.Cos(a) * r, 0, MathF.Sin(a) * r); }).ToArray(); g.Flat(raw, teeth, 0.07f, new(0, 0.05f, 0)); g.Turned(black, (0f, 0f), (0.12f, 0f), (0.12f, 0.16f), (0.09f, 0.18f), (0f, 0.18f)); for (int k = 0; k < 5; k++) { float a = k * MathF.Tau / 5; g.Rod(hole, 0.055f, 0.08f, new(0.2f * MathF.Cos(a), 0.05f, 0.2f * MathF.Sin(a))); } }, new(0.18f, 0.5f, 0.62f));
                Plate(black, 0.34f, 0.4f, 0.015f, g.Soft(0.06f, (-0.7f, 0.42f), (-0.54f, 0.42f), (-0.2f, 1.1f), (-0.34f, 1.16f)));
                g.Rod(black, 0.03f, 0.3f, new(0.5f, 1.1f, 0.27f), new(0, 0, 90));
                g.Rod(wood, 0.07f, 0.3f, new(0.58f, 1.1f, 0.27f), new(0, 0, 90));
                g.Tube(cord, 0.022f, (0.1f, 0.62f, -0.6f), (0.1f, 0.8f, 0.0f), (0.05f, 0.84f, 0.44f));
                On(raw, 0.17f, 0.2f, 0.01f, g.Soft(0.06f, (-1.0f, 0.24f), (0.7f, 0.3f), (0.7f, 0.62f), (-1.0f, 0.62f)));
                foreach (float f in new[] { 0.56f, -0.1f }) Pin(brass, f, 0.44f, 0.195f, 0.045f, 0.012f);
                Grip(raw, wood, 0.38f, 0); Guard(black, 0.14f, 0.6f, 0.16f, -0.26f, 0.12f); Trigger(raw, 0.27f, 0.18f);
                break;
            }
            case "hunting-bow": // a bent stave, horn tips, a hide grip, a string and an arrow on it
            {
                foreach (float s in new[] { -1f, 1f })
                {
                    var at = Enumerable.Range(0, 21).Select(i => { float t = i / 20f; float f = 0.12f - 1.7f * t * t + 1.15f * MathF.Pow(t, 5f); return (X: 0f, Y: s * (0.2f + 5.2f * t), F: f); }).ToArray();
                    var front = at.Select((p, i) => (p.F + 0.13f - 0.075f * i / 20f, p.Y));
                    var back = at.Select((p, i) => (p.F - 0.13f + 0.075f * i / 20f, p.Y)).Reverse();
                    Mid(wood, 0.24f, 0.03f, front.Concat(back).ToArray());
                    var end = at[^1];
                    Mid(horn, 0.27f, 0.03f, g.Soft(0.04f, (end.F - 0.09f, end.Y - s * 0.3f), (end.F + 0.1f, end.Y - s * 0.3f), (end.F + 0.08f, end.Y + s * 0.08f), (end.F - 0.07f, end.Y + s * 0.08f)));
                    foreach (int i in new[] { 5, 10, 15 }) { var p = at[i]; float t = i / 20f; Plate(hide, -0.14f, 0.14f, 0.012f, (p.F - 0.16f + 0.07f * t, p.Y - 0.08f), (p.F + 0.16f - 0.07f * t, p.Y - 0.08f), (p.F + 0.16f - 0.07f * t, p.Y + 0.08f), (p.F - 0.16f + 0.07f * t, p.Y + 0.08f)); }
                    if (near) g.Tube(cord, 0.016f, (0, end.Y, end.F - 0.03f), (0, 0.42f, -1.5f));
                }
                Mid(hide, 0.4f, 0.06f, g.Soft(0.06f, (-0.08f, -0.55f), (0.3f, -0.55f), (0.32f, 0.35f), (-0.06f, 0.35f)));
                for (int i = 0; i < 8; i++) Mid(hide, 0.43f, 0.02f, Rect(-0.09f, 0.33f, -0.52f + i * 0.105f, -0.45f + i * 0.105f));
                Mid(wood, 0.24f, 0.03f, Rect(-0.05f, 0.27f, -0.9f, 0.7f));
                if (!near) break; // (in anyone else's hands the string is their body's, drawn back by their own fingers)
                g.Tube(cord, 0.016f, (0, 0.42f, -1.5f), (0, 0.42f, -1.49f), (0, -0.2f, -1.48f));
                Lathe(shaft, 0.44f, 0.24f, (0f, -1.5f), (0.04f, -1.5f), (0.04f, 2.3f), (0f, 2.3f));
                Lathe(raw, 0.44f, 0.24f, (0.04f, 2.2f), (0.055f, 2.24f), (0.055f, 2.36f), (0.03f, 2.4f));
                Plate(raw, 0.222f, 0.258f, 0.012f, (2.34f, 0.44f), (2.42f, 0.6f), (2.9f, 0.44f), (2.42f, 0.28f));
                for (int k = 0; k < 3; k++) g.Group(new(0, 0, k * 120 + 90), () => Mid(k == 0 ? Paint("b2382a", "7a231a") : Paint("d9d2c0", "aaa28e"), 0.016f, 0.004f, (-1.4f, 0.03f), (-0.75f, 0.03f), (-0.95f, 0.17f), (-1.38f, 0.17f)), new(0.24f, 0.44f, 0));
                break;
            }
            case "beam-rifle": // a red crystal behind glass between two pale shells, cooling plates, a deep lens
            {
                GunStuff glow = Lamp("ff5a40");
                Mid(core, 0.38f, 0.05f, g.Soft(0.08f, (-1.14f, 0.16f), (2.3f, 0.2f), (2.3f, 0.84f), (-1.14f, 0.86f)));
                Mid(shell, 0.52f, 0.1f, g.Soft(0.18f, (-1.28f, 0.42f), (0.36f, 0.34f), (0.56f, 0.56f), (0.5f, 0.98f), (-0.8f, 1.02f), (-1.28f, 0.86f)));
                Mid(shell, 0.5f, 0.1f, g.Soft(0.16f, (1.42f, 0.3f), (2.5f, 0.42f), (2.6f, 0.62f), (2.4f, 0.9f), (1.4f, 0.98f), (1.34f, 0.6f)));
                Lathe(glow, 0.68f, 0, (0f, 0.5f), (0.1f, 0.52f), (0.16f, 0.64f), (0.16f, 1.28f), (0.1f, 1.4f), (0f, 1.42f));
                foreach (float f in new[] { 0.62f, 0.94f, 1.26f }) Lathe(trim, 0.68f, 0, (0.16f, f - 0.035f), (0.25f, f - 0.03f), (0.25f, f + 0.03f), (0.16f, f + 0.035f));
                foreach (float s in new[] { -1f, 1f }) g.Tube(trim, 0.03f, (s * 0.21f, 0.86f, 0.5f), (s * 0.21f, 0.86f, 1.42f));
                Slots(0.262f, -0.85f, 0.1f, 0.62f, 0.86f, 5, 0.05f, core);
                Both(glow, 0.248f, 0.01f, 0.003f, (1.6f, 0.58f), (2.3f, 0.6f), (2.3f, 0.63f), (1.6f, 0.61f));
                Lathe(core, 0.62f, 0, (0f, 2.4f), (0.12f, 2.4f), (0.12f, 4.3f), (0f, 4.3f));
                for (int i = 0; i < 8; i++) { float f = 2.72f + i * 0.13f; Lathe(trim, 0.62f, 0, (0.12f, f - 0.03f), (0.215f - i * 0.006f, f - 0.026f), (0.215f - i * 0.006f, f + 0.026f), (0.12f, f + 0.03f)); }
                Lathe(core, 0.62f, 0, (0.11f, 3.9f), (0.17f, 3.95f), (0.22f, 4.2f), (0.22f, 4.6f), (0.2f, 4.66f), (0.175f, 4.66f), (0.17f, 4.6f), (0f, 4.6f));
                Lathe(glow, 0.62f, 0, (0f, 4.59f), (0.168f, 4.6f), (0.155f, 4.66f), (0.1f, 4.71f), (0f, 4.73f));
                Hoop(trim, 0.62f, 0.215f, 0.02f, 4.34f);
                Mid(trim, 0.2f, 0.03f, g.Soft(0.05f, (-0.5f, 0.98f), (0.36f, 0.98f), (0.26f, 1.1f), (-0.4f, 1.1f)));
                Mid(core, 0.3f, 0.06f, g.Soft(0.09f, (-0.36f, 1.08f), (0.22f, 1.08f), (0.26f, 1.34f), (-0.2f, 1.38f)));
                Lathe(glow, 1.23f, 0, (0f, 0.24f), (0.075f, 0.25f), (0.06f, 0.29f), (0f, 0.3f));
                Lathe(hole, 1.24f, 0, (0f, -0.3f), (0.06f, -0.3f), (0.06f, -0.29f), (0f, -0.29f));
                Cell(glow, 0.8f, 0.24f, 0.34f);
                SkeletonStock(trim, rubber, -1.14f, 0.72f, 0.86f);
                Grip(core, shell, 0.38f, 2);
                Guard(core, 0.14f, 0.5f, 0.17f, -0.26f, 0.13f);
                Trigger(trim, 0.27f, 0.18f);
                break;
            }
            case "beam-pistol": // the same maker's small one: a shell in two halves, three cooling plates, a hooded lens
            {
                GunStuff glow = Lamp("ff5a40");
                Mid(core, 0.32f, 0.05f, g.Soft(0.07f, (-0.61f, 0.12f), (0.99f, 0.14f), (1.1f, 0.4f), (0.99f, 0.76f), (-0.61f, 0.8f)));
                Mid(shell, 0.44f, 0.09f, g.Soft(0.14f, (-0.8f, 0.56f), (-0.5f, 0.3f), (0.42f, 0.32f), (0.62f, 0.56f), (0.52f, 0.86f), (-0.5f, 0.92f), (-0.8f, 0.8f)));
                Lathe(glow, 0.56f, 0, (0f, 0.5f), (0.11f, 0.52f), (0.14f, 0.6f), (0.14f, 0.86f), (0f, 0.88f));
                Lathe(trim, 0.56f, 0, (0.13f, 0.7f), (0.22f, 0.705f), (0.22f, 0.755f), (0.13f, 0.76f));
                foreach (float s in new[] { -1f, 1f }) g.Tube(trim, 0.025f, (s * 0.17f, 0.7f, 0.5f), (s * 0.17f, 0.7f, 0.98f));
                Mid(shell, 0.4f, 0.07f, g.Soft(0.1f, (0.92f, 0.28f), (1.3f, 0.36f), (1.34f, 0.54f), (1.26f, 0.76f), (0.92f, 0.8f), (0.88f, 0.54f)));
                Lathe(core, 0.56f, 0, (0f, 1.2f), (0.1f, 1.2f), (0.1f, 1.7f), (0f, 1.7f));
                for (int i = 0; i < 3; i++) Lathe(trim, 0.56f, 0, (0.1f, 1.38f + i * 0.09f), (0.165f, 1.385f + i * 0.09f), (0.165f, 1.42f + i * 0.09f), (0.1f, 1.425f + i * 0.09f));
                Lathe(core, 0.56f, 0, (0.09f, 1.64f), (0.18f, 1.72f), (0.18f, 1.94f), (0.165f, 1.99f), (0.143f, 1.99f), (0.138f, 1.93f), (0f, 1.93f));
                Lathe(glow, 0.56f, 0, (0f, 1.92f), (0.136f, 1.93f), (0.125f, 1.99f), (0.08f, 2.03f), (0f, 2.045f));
                Slots(0.222f, -0.45f, 0.2f, 0.56f, 0.76f, 4, 0.04f, core);
                Mid(trim, 0.12f, 0.02f, g.Soft(0.03f, (-0.5f, 0.89f), (0.3f, 0.85f), (0.26f, 0.93f), (-0.46f, 0.97f)));
                Both(core, 0.035f, 0.035f, 0.008f, Rect(-0.44f, -0.36f, 0.95f, 1.05f));
                Box(core, 1.02f, 1.1f, 0.78f, 0.93f, 0.04f, 0f, 0.008f);
                Box(glow, 1.02f, 1.1f, 0.93f, 0.96f, 0.04f, 0f, 0.004f);
                Cell(glow, 0.62f, 0.2f, 0.28f);
                Grip(core, shell, 0.36f, 2);
                Guard(core, 0.13f, 0.36f, 0.14f, -0.24f, 0.12f);
                Trigger(trim, 0.22f, 0.14f);
                break;
            }
            case "hornet-hive": // a warm pouch grown over the forearm, brood cells open in its side, ribs round it, a short neck to leave by
            {
                GunStuff honey = Lamp("ffa83a"), wax = new("c08a3c", "85591f") { Edge = "f0c884", Bump = 0.2f, Grain = 4f, Rough = 0.5f };
                Mid(chitin, 0.56f, 0.06f, g.Soft(0.12f, (-1.1f, 0.1f), (0.9f, 0.18f), (1.1f, 0.34f), (0.7f, 0.42f), (-1.1f, 0.36f), (-1.3f, 0.22f)));
                foreach (float f in new[] { -0.8f, 0.1f }) Mid(chitin, 0.68f, 0.05f, g.Soft(0.08f, (f, 0.06f), (f + 0.26f, 0.08f), (f + 0.22f, 0.5f), (f + 0.04f, 0.5f)));
                Lathe(flesh, 0.98f, 0, (0f, -1.2f), (0.3f, -1.14f), (0.56f, -0.92f), (0.72f, -0.55f), (0.77f, -0.1f), (0.7f, 0.35f), (0.52f, 0.7f), (0.36f, 0.95f), (0.3f, 1.2f), (0.33f, 1.38f));
                Lathe(chitin, 0.98f, 0, (0.31f, 1.3f), (0.4f, 1.34f), (0.44f, 1.44f), (0.36f, 1.54f), (0.26f, 1.5f), (0.22f, 1.3f));
                Lathe(honey, 0.98f, 0, (0f, 1.3f), (0.24f, 1.3f), (0.24f, 1.31f), (0f, 1.32f));
                for (int k = 0; k < 7; k++) { float a = k * MathF.Tau / 7; g.Group(new(0, 0, k * 360f / 7f), () => Mid(horn, 0.09f, 0.02f, (1.4f, 0.36f), (1.56f, 0.38f), (1.78f, 0.2f), (1.54f, 0.3f)), new(0, 0.98f, 0)); }
                foreach (var (f, r) in new[] { (-0.88f, 0.63f), (-0.42f, 0.77f), (0.52f, 0.66f), (0.92f, 0.42f) }) Hoop(horn, 0.98f, r, 0.055f, f);
                foreach (float s in new[] { -1f, 1f }) foreach (var (u, v) in new[] { (0f, 0f), (1f, 0f), (-1f, 0f), (0.5f, 0.87f), (-0.5f, 0.87f), (0.5f, -0.87f), (-0.5f, -0.87f) }) { float f = 0.05f + u * 0.25f, y = v * 0.25f, skin = f < -0.1f ? 0.72f + (f + 0.55f) / 0.45f * 0.05f : 0.77f - (f + 0.1f) / 0.45f * 0.07f, x = MathF.Sqrt(MathF.Max(0.1f, skin * skin - y * y)); g.Group(new(0, 0, s > 0 ? -90 + Mathf.RadToDeg(MathF.Asin(y / skin)) : 90 - Mathf.RadToDeg(MathF.Asin(y / skin))), () => { g.Turned(wax, (0.09f, 0f), (0.145f, 0f), (0.13f, 0.06f), (0.095f, 0.06f), (0.085f, 0f)); g.Rod(honey, 0.1f, 0.06f, new(0, 0.01f, 0)); }, new(s * (x - 0.015f), 0.98f + y, -f)); }
                foreach (float s in new[] { -1f, 1f }) g.Tube(vessel, 0.035f, (s * 0.1f, 0.42f, -1.0f), (s * 0.5f, 0.62f, -0.75f), (s * 0.62f, 0.55f, -0.1f), (s * 0.3f, 0.7f, 0.8f));
                Mid(chitin, 0.34f, 0.09f, g.Soft(0.12f, (0.2f, 0.2f), (0.12f, -0.3f), (-0.1f, -0.96f), (-0.44f, -0.9f), (-0.24f, -0.2f), (-0.3f, 0.2f)));
                for (int i = 0; i < 4; i++) Mid(horn, 0.38f, 0.03f, g.Soft(0.03f, (0.13f - i * 0.06f, -0.2f - i * 0.17f), (0.11f - i * 0.06f, -0.28f - i * 0.17f), (-0.27f - i * 0.05f, -0.24f - i * 0.17f), (-0.25f - i * 0.05f, -0.16f - i * 0.17f)));
                break;
            }
            case "wormspitter": // a ribbed gullet with teeth round its mouth and a worm's head in it, a pulsing bulb behind
            {
                GunStuff glow = Lamp("9adf6a"), pale = new("d8b48e", "a27a58") { Edge = "f5dcc0", Bump = 0.25f, Grain = 5f, Rough = 0.4f };
                Mid(chitin, 0.5f, 0.06f, g.Soft(0.12f, (-1.5f, 0.12f), (1.2f, 0.16f), (1.5f, 0.36f), (0.9f, 0.4f), (-1.5f, 0.34f)));
                for (int i = 0; i < 6; i++) Mid(chitin, 0.6f, 0.04f, g.Soft(0.06f, (-1.3f + i * 0.44f, 0.08f), (-1.0f + i * 0.44f, 0.08f), (-1.06f + i * 0.44f, 0.46f), (-1.24f + i * 0.44f, 0.46f)));
                var line = new List<(float, float)> { (0f, -0.55f), (0.5f, -0.5f) };
                for (int i = 0; i < 8; i++) { float f = -0.4f + i * 0.3f, r = 0.62f - i * 0.012f; line.Add((r - 0.09f, f)); line.Add((r, f + 0.08f)); line.Add((r, f + 0.2f)); line.Add((r - 0.09f, f + 0.28f)); } line.Add((0.5f, 2.02f));
                line.Add((0.62f, 2.2f));
                line.Add((0.58f, 2.34f));
                line.Add((0.42f, 2.32f));
                line.Add((0.34f, 1.9f));
                Lathe(flesh, 0.92f, 0, line.ToArray());
                for (int k = 0; k < 10; k++) g.Group(new(0, 0, k * 36), () => Mid(horn, 0.1f, 0.02f, (2.24f, 0.44f), (2.3f, 0.56f), (2.62f, 0.34f), (2.4f, 0.4f)), new(0, 0.92f, 0));
                var worm = new List<(float, float)> { (0f, 1.6f) };
                for (int i = 0; i < 4; i++) { float f = 1.62f + i * 0.17f; worm.Add((0.27f, f)); worm.Add((0.31f, f + 0.05f)); worm.Add((0.31f, f + 0.11f)); worm.Add((0.27f, f + 0.165f)); } worm.Add((0.24f, 2.36f));
                worm.Add((0.12f, 2.46f));
                worm.Add((0f, 2.48f));
                Lathe(pale, 0.92f, 0, worm.ToArray());
                for (int k = 0; k < 3; k++) g.Group(new(0, 0, k * 120 + 30), () => Mid(chitin, 0.06f, 0.015f, (2.36f, 0.1f), (2.42f, 0.2f), (2.62f, 0.06f), (2.48f, 0.08f)), new(0, 0.92f, 0));
                Lathe(flesh, 0.98f, 0, (0f, -2.0f), (0.3f, -1.96f), (0.6f, -1.74f), (0.78f, -1.4f), (0.8f, -1.1f), (0.66f, -0.76f), (0.5f, -0.5f));
                Hoop(chitin, 0.96f, 0.6f, 0.08f, -0.62f);
                foreach (float s in new[] { -1f, 1f }) foreach (var (f, y, r) in new[] { (-1.3f, 1.42f, 0.2f), (-1.62f, 1.1f, 0.15f), (-1.02f, 1.1f, 0.13f), (-1.36f, 0.86f, 0.17f) }) { float x = 0.79f * MathF.Sqrt(MathF.Max(0.1f, 1f - MathF.Pow((y - 0.98f) / 0.8f, 2f) - MathF.Pow((f + 1.25f) / 0.8f, 2f))); g.Ball(chitin, r, r * 2f, new(s * (x - r * 0.45f), y, -f)); g.Group(new(0, 0, s * -90), () => g.Turned(glow with { Edge = glow.Base }, (0.56f * r, 0.78f * r), (0.4f * r, 0.96f * r), (0f, 1.05f * r)), new(s * (x - r * 0.45f), y, -f)); }
                foreach (float s in new[] { -1f, 1f }) { g.Tube(vessel, 0.045f, (s * 0.5f, 0.7f, -1.2f), (s * 0.72f, 0.6f, -0.5f), (s * 0.6f, 0.62f, 0.4f), (s * 0.45f, 0.6f, 1.3f)); g.Tube(vessel, 0.028f, (s * 0.62f, 1.1f, -0.9f), (s * 0.66f, 1.14f, -0.2f), (s * 0.56f, 1.16f, 0.7f)); }
                Mid(chitin, 0.34f, 0.09f, g.Soft(0.12f, (0.2f, 0.2f), (0.12f, -0.3f), (-0.1f, -0.96f), (-0.44f, -0.9f), (-0.24f, -0.2f), (-0.3f, 0.2f)));
                for (int i = 0; i < 4; i++) Mid(horn, 0.38f, 0.03f, g.Soft(0.03f, (0.13f - i * 0.06f, -0.2f - i * 0.17f), (0.11f - i * 0.06f, -0.28f - i * 0.17f), (-0.27f - i * 0.05f, -0.24f - i * 0.17f), (-0.25f - i * 0.05f, -0.16f - i * 0.17f)));
                break;
            }
            default: throw new ArgumentException($"no gun is drawn for '{id}'");
        }
        return g;
    }
}
