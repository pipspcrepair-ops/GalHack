using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Slice.Tools;

/// <summary>Parts, components, tins and ammunition, each drawn as what it is made of and does, in the materials' own surface, steel and bolts.</summary>
public static partial class MaterialLooks
{
    /// <summary>The look of a part, a component, a thing used up or ammunition, by its item's id; one without a look of its own stops whatever asks for it.</summary>
    public static Node3D OfPart(string id)
    {
        var root = new Node3D();
        var dice = new Random(id.Aggregate(17, (h, c) => (h * 31 + c) & 0xfffff));
        Node3D into = root;
        void Add(Mesh mesh, Matter m, Vector3 at, Vector3? turn = null) =>
            into.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = Made(m, R(dice, 0f, 40f)), Position = at, RotationDegrees = turn ?? Vector3.Zero });
        void Group(Vector3 turn, Action draw, Vector3? at = null)
        {
            Node3D was = into;
            into = new Node3D { RotationDegrees = turn, Position = at ?? Vector3.Zero };
            was.AddChild(into);
            draw();
            into = was;
        }
        // Colours of the set: rubber, cream case, brass, glass over dark, a lamp of each kind.
        Matter rubber = new("2e3036", "1c1e22") { Edge = "5c606a", Bump = 0.1f }, cream = new("d6d2c4", "aeaa9c") { Edge = "f4f1e6", Bump = 0.08f, Grain = 2f }, brass = Metal("d9ab4a", "93681f", "ffe9a8"), gold = Metal("f2bd24", "b87c10", "fff2a8"),
            iron = Metal("7f868d", "565c63", "cdd3d8"), pane = new("12161d", "0a0d12") { Edge = "4a5564", Bump = 0f, Rough = 0.2f, Metal = 0.4f }, cobalt = Metal("3f74cf", "24478f", "a9cbff"), rose = Metal("cb93a6", "93606f", "ffdde8"), gravium = Metal("8a6ad2", "56409a", "dccdff"), star = Metal("dcebff", "a9c4ee", "ffffff"),
            lead = Metal("7c828c", "4c5159", "bfc6d0"), clay = new("ece6d8", "cfc7b4") { Edge = "ffffff", Bump = 0.05f }, soot = new("33323a", "1d1c22") { Edge = "64626e", Bump = 0.5f, Grain = 6f };
        Matter Lamp(string c) => new(c, c) { Edge = "ffffff", Lit = 0.9f, Bump = 0f };
        Matter Paint(string c, string d) => new(c, d) { Edge = new Color(c).Lightened(0.45f).ToHtml(false), Bump = 0.08f, Grain = 2f, Rough = 0.5f };
        void Ring(float r, float w, Matter m, Vector3 at, Vector3? turn = null) => Add(new TorusMesh { InnerRadius = r - w, OuterRadius = r + w, Rings = 48, RingSegments = 12 }, m, at, turn);
        void Bolt(Vector3 at, float r, Matter m, Vector3? turn = null) { Add(Rod(r * 1.5f, r * 0.35f, 20), Dark, at, turn); Add(Rod(r, r * 1.1f, 6), m, at, turn); }
        void Round(int n, float r, Action<int> each, float from = 0f) { for (int i = 0; i < n; i++) { int k = i; float a = from + 360f * i / n; Group(new(0, a, 0), () => Group(Vector3.Zero, () => each(k), new(r, 0, 0))); } }
        void Coil(float r, float w, float high, int n, Matter m, float y = 0f) { for (int i = 0; i < n; i++) Ring(r, w, m, new(0, y - high / 2f + high * (i + 0.5f) / n, 0)); }
        void Tilted(Action draw) => Group(new(-44, -28, 0), draw);
        Vector3[] Gear(int teeth, float r, float deep) => Enumerable.Range(0, teeth * 4).Select(i => { float a = MathF.Tau * (i + 0.5f) / (teeth * 4), at = i % 4 < 2 ? r : r - deep; return new Vector3(MathF.Cos(a) * at, 0, MathF.Sin(a) * at); }).ToArray();
        // One round of a gun, standing on its head: a brass case, its neck, its bullet.
        void Shot(float r, float high, float neck, float nose, Matter bullet, Matter shell = null)
        {
            Matter c = shell ?? brass;
            Add(Turned((0f, 0f), (r * 0.98f, 0f), (r * 1.06f, r * 0.08f), (r * 1.06f, r * 0.24f), (r * 0.86f, r * 0.34f), (r * 0.86f, r * 0.5f), (r, r * 0.64f), (r, high * 0.86f), (neck, high), (neck, high + r * 0.5f), (0f, high + r * 0.5f)), c, Vector3.Zero);
            float b = neck * 0.94f, y = high + r * 0.5f;
            Add(Turned((b, y - 0.01f), (b, y + nose * 0.3f), (b * 0.9f, y + nose * 0.55f), (b * 0.66f, y + nose * 0.78f), (b * 0.36f, y + nose * 0.94f), (0f, y + nose)), bullet, Vector3.Zero);
        }
        void Case(float x, float y, float z, Matter body, Matter frame, float w = 0.05f) // a box with its edges in another metal
        {
            Add(Block(x, y, z, 0.012f), body, Vector3.Zero);
            foreach (float a in new[] { -1f, 1f }) foreach (float b in new[] { -1f, 1f })
            {
                Add(Block(w, y + 0.02f, w, 0.012f), frame, new(a * (x / 2f - w * 0.3f), 0, b * (z / 2f - w * 0.3f)));
                Add(Block(x, w, w, 0.012f), frame, new(0, a * (y / 2f - w * 0.3f), b * (z / 2f - w * 0.3f)));
                Add(Block(w, w, z, 0.012f), frame, new(b * (x / 2f - w * 0.3f), a * (y / 2f - w * 0.3f), 0));
            }
        }
        void Pile(int n, Action<int> one, float r, float y0) { for (int i = 0; i < n; i++) { int k = i; float a = i * 2.4f, d = r * MathF.Sqrt((i + 0.5f) / n); Group(new(R(dice, 0, 360), R(dice, 0, 360), R(dice, 0, 360)), () => one(k), new(d * MathF.Cos(a), y0 + 0.24f * (1f - d / r), d * MathF.Sin(a))); } }
        void Nozzle(float r, float high) // a bell, mouth down, ringed with its cooling pipes, a white lining inside
        {
            Add(Turned((r, 0f), (r * 1.05f, high * 0.03f), (r * 0.9f, high * 0.3f), (r * 0.66f, high * 0.55f), (r * 0.4f, high * 0.72f), (r * 0.36f, high * 0.78f), (r * 0.52f, high * 0.86f), (r * 0.52f, high), (0f, high)), Metal("9a8f8a", "5e5450", "e6d8cf"), Vector3.Zero);
            Matter warm = new("b99f86", "8d745e") { Edge = "dcc6ae", Bump = 0.05f }, burnt = new("5d4a40", "3a2d28") { Edge = "8a7060", Bump = 0.1f };
            Add(Turned((r * 0.9f, high * 0.17f), (r * 0.97f, 0.002f), (r, 0f)), clay, Vector3.Zero);
            Add(Turned((r * 0.72f, high * 0.4f), (r * 0.82f, high * 0.3f), (r * 0.9f, high * 0.17f)), warm, Vector3.Zero);
            Add(Turned((r * 0.3f, high * 0.7f), (r * 0.58f, high * 0.55f), (r * 0.72f, high * 0.4f)), burnt, Vector3.Zero);
            foreach (var (at, f) in new[] { (0.06f, 1.04f), (0.2f, 0.98f), (0.34f, 0.89f), (0.48f, 0.77f) }) Ring(r * f, r * 0.045f, Copper, new(0, high * at, 0));
            Add(Rod(r * 0.34f, 0.004f, 32), Lamp("ff9a4a"), new(0, high * 0.68f, 0));
            Round(6, r * 0.42f, _ => Bolt(new(0, high * 1.01f, 0), r * 0.05f, Bright), 15f);
        }
        switch (id)
        {
            // ---- parts
            case "iron-plate":
                Tilted(() =>
                {
                    void One() { Add(Block(1.04f, 0.075f, 1.04f, 0.02f), iron, Vector3.Zero); foreach (float x in new[] { -0.4f, 0.4f }) foreach (float z in new[] { -0.4f, 0.4f }) { Add(Rod(0.062f, 0.078f), iron, new(x, 0, z)); Add(Rod(0.046f, 0.08f), pane, new(x, 0, z)); } }
                    Group(new(0, 11, 0), One, new(0.05f, -0.1f, 0.04f));
                    One();
                });
                break;
            case "hardened-plate":
                Tilted(() =>
                {
                    Matter hard = Metal("5d6474", "3a3f4d", "c3cbe0");
                    Add(Block(1.02f, 0.15f, 1.02f, 0.035f), hard, Vector3.Zero);
                    Add(Block(0.72f, 0.03f, 0.72f, 0.014f), hard with { Base = "6d7588" }, new(0, 0.08f, 0));
                    foreach (float k in new[] { -1f, 1f }) { Add(Block(0.84f, 0.012f, 0.066f, 0f), gravium with { Lit = 0.35f }, new(0, 0.073f, k * 0.39f)); Add(Block(0.066f, 0.012f, 0.84f, 0f), gravium with { Lit = 0.35f }, new(k * 0.39f, 0.073f, 0)); }
                    foreach (float x in new[] { -0.45f, 0.45f }) foreach (float z in new[] { -0.45f, 0.45f }) Bolt(new(x, 0.085f, z), 0.034f, Bright);
                });
                break;
            case "combat-plate":
                // Cut back at one corner to show what it is made of: hard plate, a bed of ceramic tiles, hard plate.
                Tilted(() =>
                {
                    Matter hard = Metal("474c5c", "2c303c", "aab3cc");
                    Add(Block(1.04f, 0.09f, 1.04f, 0.02f), hard, new(0, -0.11f, 0));
                    for (int x = 0; x < 6; x++) for (int z = 0; z < 6; z++) Add(Block(0.155f, 0.1f, 0.155f, 0.016f), clay, new(-0.4125f + 0.165f * x, -0.015f, -0.4125f + 0.165f * z));
                    Vector3[] cut = { new(0.52f, 0, 0.52f), new(-0.52f, 0, 0.52f), new(-0.52f, 0, -0.52f), new(-0.02f, 0, -0.52f), new(0.52f, 0, 0.02f) };
                    Add(Flat(cut, 0.09f), hard, new(0, 0.08f, 0));
                    Add(Flat(cut.Select(c => c * 0.8f).ToArray(), 0.02f), hard with { Base = "565c6f" }, new(-0.02f, 0.13f, 0.02f));
                    Add(Block(0.72f, 0.02f, 0.035f, 0.004f), gravium with { Lit = 0.4f }, new(0.25f, 0.128f, -0.25f), new(0, -45, 0));
                    foreach (var (x, z) in new[] { (-0.44f, 0.44f), (0.44f, 0.44f), (-0.44f, -0.44f) }) Bolt(new(x, 0.135f, z), 0.034f, Bright);
                });
                break;
            case "concrete-plate":
                Tilted(() =>
                {
                    Matter mix = new("aaa79f", "85827b") { Edge = "cfccc4", Grain = 5f, Bump = 0.4f, Flecks = 17f, Vein = "77746e", Rough = 0.95f };
                    Add(Block(0.96f, 0.2f, 0.96f, 0.018f), mix, Vector3.Zero);
                    foreach (float x in new[] { -0.3f, 0f, 0.3f }) { Add(Rod(0.026f, 1.26f, 10), Metal("8a5a42", "5c3a2a", "c48f6e"), new(x, 0, 0), new(90, 0, 0)); Add(Rod(0.026f, 1.26f, 10), Metal("8a5a42", "5c3a2a", "c48f6e"), new(0, 0.03f, x), new(0, 0, 90)); }
                    foreach (float x in new[] { -0.3f, 0.3f }) foreach (float z in new[] { -0.3f, 0.3f }) Add(Rod(0.05f, 0.204f), new("5e5c57", "4a4844"), new(x, 0, z));
                });
                break;
            case "glass-plate":
                Group(new(-4, -22, 0), () =>
                {
                    Add(Block(0.86f, 0.86f, 0.08f, 0f), new("a6e4da", "8fd3c8") { Edge = "d6f6f0", Clear = 0.52f, Lit = 0.25f, Rough = 0.6f, Bump = 0f, Grain = 0.5f }, Vector3.Zero);
                    foreach (float k in new[] { -1f, 1f }) { Add(Block(1.04f, 0.1f, 0.16f, 0.022f), Steel, new(0, k * 0.47f, 0)); Add(Block(0.1f, 0.84f, 0.16f, 0.022f), Steel, new(k * 0.47f, 0, 0)); Add(Block(0.86f, 0.02f, 0.1f, 0f), rubber, new(0, k * 0.41f, 0)); Add(Block(0.02f, 0.82f, 0.1f, 0f), rubber, new(k * 0.41f, 0, 0)); }
                    foreach (float x in new[] { -0.47f, 0.47f }) foreach (float y in new[] { -0.47f, 0.47f }) { Add(Block(0.15f, 0.15f, 0.19f, 0.022f), Dark, new(x, y, 0)); Bolt(new(x, y, -0.1f), 0.028f, Bright, new(90, 0, 0)); }
                });
                break;
            case "precursor-plate":
                Tilted(() =>
                {
                    Matter old = Metal("b07a32", "6d4417", "ffd98e"), jade = Lamp("56e2aa");
                    Vector3[] eight = Enumerable.Range(0, 8).Select(i => MathF.Tau * (i + 0.5f) / 8f).Select(a => new Vector3(MathF.Cos(a), 0, MathF.Sin(a)) * 0.62f).ToArray();
                    Add(Flat(eight, 0.13f), old, Vector3.Zero);
                    Add(Flat(eight.Select(c => c * 0.86f).ToArray(), 0.03f), old with { Base = "c98f42" }, new(0, 0.075f, 0));
                    Ring(0.3f, 0.016f, jade, new(0, 0.09f, 0));
                    Round(4, 0.41f, _ => Add(Block(0.2f, 0.02f, 0.026f, 0f), jade, new(0, 0.088f, 0)));
                    Add(Turned((0.16f, 0.09f), (0.16f, 0.12f), (0.14f, 0.14f), (0f, 0.14f)), old, Vector3.Zero);
                    Add(Rod(0.07f, 0.03f), jade, new(0, 0.14f, 0));
                });
                break;
            case "copper-wire":
                Group(new(-38, -20, 6), () =>
                {
                    for (int i = 0; i < 26; i++) Ring(0.44f + R(dice, -0.07f, 0.07f), 0.022f, Copper, new(R(dice, -0.02f, 0.02f), R(dice, -0.13f, 0.13f), R(dice, -0.02f, 0.02f)), new(R(dice, -5, 5), 0, R(dice, -5, 5)));
                    Round(3, 0.44f, _ => { foreach (float x in new[] { -0.105f, 0.105f }) Add(Block(0.022f, 0.34f, 0.1f, 0.008f), rubber, new(x, 0, 0)); foreach (float y in new[] { -0.165f, 0.165f }) Add(Block(0.23f, 0.022f, 0.1f, 0.008f), rubber, new(0, y, 0)); }, 40f);
                    Add(Rod(0.022f, 0.42f, 12), Copper, new(0.3f, 0.06f, -0.52f), new(0, 25, 78));
                });
                break;
            case "winding":
                Group(new(-12, -30, 24), () =>
                {
                    Add(Turned((0.13f, 0.455f), (0.2f, 0.455f), (0.2f, 0.49f), (0.19f, 0.5f), (0.13f, 0.5f)), iron, Vector3.Zero); Add(Rod(0.131f, 0.004f), new("08090b", "08090b"), new(0, 0.47f, 0));
                    foreach (float y in new[] { -0.42f, 0.42f }) Add(Turned((0f, y - 0.035f), (0.41f, y - 0.035f), (0.425f, y - 0.02f), (0.425f, y + 0.02f), (0.41f, y + 0.035f), (0f, y + 0.035f)), new("4a3426", "2e2018") { Edge = "8a6a4e", Bump = 0.1f }, Vector3.Zero);
                    Coil(0.34f, 0.045f, 0.77f, 9, Copper);
                    Add(Rod(0.03f, 0.3f, 12), Copper, new(0.3f, 0.52f, -0.16f), new(0, 0, -24)); Add(Rod(0.03f, 0.3f, 12), Copper, new(-0.28f, 0.52f, -0.18f), new(0, 0, 24));
                });
                break;
            case "circuit-board":
                Tilted(() =>
                {
                    Matter chip = new("26282d", "191a1e") { Edge = "565a64", Bump = 0f }, line = Metal("d9a052", "a5722c", "ffe0a8");
                    Add(Block(1.16f, 0.05f, 0.86f, 0.01f), new("1d7a50", "125a3a") { Edge = "4fc492", Bump = 0.05f }, Vector3.Zero);
                    foreach (var (x, z, a, b) in new[] { (-0.36f, 0.25f, 0.3f, 0.02f), (-0.36f, 0.2f, 0.3f, 0.02f), (-0.36f, 0.15f, 0.3f, 0.02f), (0.12f, -0.26f, 0.02f, 0.2f), (0.17f, -0.26f, 0.02f, 0.2f), (0.22f, -0.26f, 0.02f, 0.2f), (-0.2f, -0.3f, 0.5f, 0.02f), (0.42f, 0.02f, 0.02f, 0.5f), (0.46f, 0.02f, 0.02f, 0.5f), (-0.44f, -0.12f, 0.02f, 0.38f) }) Add(Block(a, 0.054f, b, 0f), line, new(x, 0, z));
                    void Chip(float x, float z, float w, float d) { Add(Block(w, 0.09f, d, 0.01f), chip, new(x, 0.06f, z)); for (float p = -w / 2f + 0.03f; p < w / 2f - 0.01f; p += 0.055f) foreach (float k in new[] { -1f, 1f }) Add(Block(0.022f, 0.03f, 0.05f, 0f), gold, new(x + p, 0.035f, z + k * (d / 2f + 0.015f))); }
                    Chip(0.1f, 0.08f, 0.36f, 0.36f); Chip(-0.3f, -0.08f, 0.2f, 0.16f); Chip(0.33f, -0.22f, 0.16f, 0.12f);
                    foreach (var (x, z) in new[] { (-0.42f, 0.3f), (-0.28f, 0.3f), (0.38f, 0.3f) }) { Add(Rod(0.05f, 0.14f), Paint("3b6fc4", "264a86"), new(x, 0.09f, z)); Add(Rod(0.042f, 0.01f), Bright, new(x, 0.163f, z)); }
                    for (int i = 0; i < 9; i++) Add(Block(0.05f, 0.056f, 0.1f, 0f), gold, new(-0.34f + 0.085f * i, 0, -0.385f));
                    foreach (float x in new[] { -0.53f, 0.53f }) foreach (float z in new[] { -0.37f, 0.37f }) Add(Rod(0.032f, 0.056f), Bright, new(x, 0, z));
                });
                break;
            case "servo":
                Group(new(0, 38, 0), () => Group(new(0, 0, -90), () =>
                {
                    Add(Turned((0f, -0.55f), (0.3f, -0.55f), (0.33f, -0.52f), (0.33f, 0.16f), (0f, 0.16f)), Dark, Vector3.Zero);
                    for (int i = 0; i < 7; i++) Add(Turned((0.33f, -0.44f + 0.075f * i), (0.37f, -0.44f + 0.075f * i), (0.37f, -0.41f + 0.075f * i), (0.33f, -0.41f + 0.075f * i)), Steel, Vector3.Zero);
                    Add(Block(0.8f, 0.09f, 0.8f, 0.03f), Steel, new(0, 0.18f, 0));
                    foreach (float x in new[] { -0.32f, 0.32f }) foreach (float z in new[] { -0.32f, 0.32f }) Bolt(new(x, 0.24f, z), 0.045f, Bright);
                    Add(Rod(0.09f, 0.4f), Bright, new(0, 0.4f, 0));
                    Add(Flat(Gear(14, 0.31f, 0.065f), 0.14f), brass, new(0, 0.42f, 0));
                    Add(Rod(0.14f, 0.18f), brass, new(0, 0.43f, 0));
                    Add(Rod(0.06f, 0.02f, 6), Dark, new(0, 0.605f, 0));
                    Add(Block(0.2f, 0.24f, 0.2f, 0.02f), rubber, new(-0.36f, -0.36f, 0)); Add(Rod(0.035f, 0.1f), Copper, new(-0.48f, -0.36f, 0), new(0, 0, 90));
                }));
                break;
            case "nozzle": Group(new(104, 10, 0), () => Nozzle(0.56f, 1f)); break;
            case "gun-barrel":
                foreach (var (at, t) in new[] { (new Vector3(0.08f, -0.2f, 0.12f), -52f), (new Vector3(-0.08f, 0.2f, -0.12f), -52f) })
                    Group(new(0, -24, t), () =>
                    {
                        Matter gun = Metal("98a1b0", "6a7280", "eaf1fc");
                        Add(Turned((0f, -0.78f), (0.202f, -0.78f), (0.225f, -0.765f), (0.225f, -0.5f), (0.194f, -0.46f), (0.163f, -0.1f), (0.139f, 0.5f), (0.139f, 0.56f), (0.194f, 0.58f), (0.194f, 0.76f), (0.178f, 0.775f), (0.093f, 0.775f), (0.085f, 0.74f), (0f, 0.74f)), gun, Vector3.Zero);
                        for (int i = 0; i < 6; i++) Ring(0.227f, 0.014f, Bright, new(0, -0.74f + 0.035f * i, 0));
                        Add(Rod(0.087f, 0.004f), new("08090b", "08090b"), new(0, 0.755f, 0));
                        Round(4, 0.19f, _ => Add(Block(0.02f, 0.1f, 0.05f, 0f), pane, new(0, 0.67f, 0)), 20f);
                        Ring(0.196f, 0.02f, Copper, new(0, -0.44f, 0));
                    }, at);
                break;
            case "propellant":
                // A squat can, its lid off, full of black grains.
                Add(Turned((0f, -0.42f), (0.45f, -0.42f), (0.47f, -0.4f), (0.47f, 0.12f), (0.45f, 0.14f), (0.42f, 0.14f), (0.42f, 0.02f), (0f, 0.02f)), Paint("b5452e", "7c2b1c"), Vector3.Zero);
                foreach (float y in new[] { -0.38f, 0.1f }) Ring(0.47f, 0.02f, Steel, new(0, y, 0));
                Add(Turned((0.473f, -0.24f), (0.476f, -0.23f), (0.476f, -0.05f), (0.473f, -0.04f)), cream, Vector3.Zero);
                Pile(110, _ => Add(Rod(0.036f, 0.09f, 8), soot, Vector3.Zero), 0.38f, 0.05f);
                for (int i = 0; i < 9; i++) Add(Rod(0.036f, 0.09f, 8), soot, new(-0.5f + R(dice, -0.14f, 0.2f), -0.38f, -0.42f + R(dice, -0.12f, 0.12f)), new(90, R(dice, 0, 180), 0));
                break;
            case "magnet":
                Group(new(0, -26, -16), () =>
                {
                    Vector3[] bow = new[] { new Vector3(-0.32f, 0.3f, 0), new(-0.32f, 0.1f, 0) }.Concat(Enumerable.Range(0, 21).Select(i => MathF.PI + MathF.PI * i / 20f).Select(a => new Vector3(0.32f * MathF.Cos(a), 0.32f * MathF.Sin(a), 0))).Concat(new[] { new Vector3(0.32f, 0.1f, 0), new(0.32f, 0.3f, 0) }).ToArray();
                    Add(Swept(bow, 0.26f, 0.3f, 0.02f), rose, Vector3.Zero);
                    foreach (float x in new[] { -0.32f, 0.32f }) { Add(Block(0.265f, 0.22f, 0.305f, 0.02f), Bright, new(x, 0.4f, 0)); Add(Block(0.275f, 0.03f, 0.315f, 0f), Dark, new(x, 0.29f, 0)); }
                });
                break;
            case "machine-frame":
                Group(new(0, 12, 0), () =>
                {
                    const float S = 0.42f, W = 0.13f;
                    foreach (float a in new[] { -S, S }) foreach (float b in new[] { -S, S }) { Add(Block(W, 2f * S, W, 0.02f), cobalt, new(a, 0, b)); Add(Block(2f * S, W, W, 0.02f), cobalt, new(0, a, b)); Add(Block(W, W, 2f * S, 0.02f), cobalt, new(b, a, 0)); }
                    foreach (float x in new[] { -S, S }) foreach (float y in new[] { -S, S }) foreach (float z in new[] { -S, S }) Add(Block(0.19f, 0.19f, 0.19f, 0.03f), Steel, new(x, y, z));
                    foreach (float x in new[] { -S, S }) foreach (float y in new[] { -S, S }) { Bolt(new(x, y, -S - 0.1f), 0.034f, Bright, new(90, 0, 0)); }
                    foreach (float z in new[] { -S, S }) foreach (float y in new[] { -S, S }) Bolt(new(S + 0.1f, y, z), 0.034f, Bright, new(0, 0, 90));
                    Add(Block(0.07f, 1.02f, 0.05f, 0.01f), iron, new(0, 0, S), new(0, 0, 45)); Add(Block(0.05f, 1.02f, 0.07f, 0.01f), iron, new(-S, 0, 0), new(45, 0, 0));
                    Add(Block(0.72f, 0.04f, 0.72f, 0.01f), Dark, new(0, -S + 0.03f, 0));
                });
                break;
            case "logic-module":
                Group(new(-30, -26, 0), () =>
                {
                    Add(Block(1f, 0.06f, 0.8f, 0.01f), new("1f3d6e", "142a4e") { Edge = "5c8bd0", Bump = 0.05f }, new(0, -0.12f, 0));
                    for (int i = 0; i < 11; i++) foreach (float z in new[] { -0.4f, 0.4f }) { Add(Block(0.045f, 0.05f, 0.07f, 0f), gold, new(-0.43f + 0.086f * i, -0.12f, z)); Add(Block(0.045f, 0.16f, 0.025f, 0f), gold, new(-0.43f + 0.086f * i, -0.19f, z * 1.07f)); }
                    Add(Block(0.72f, 0.14f, 0.56f, 0.03f), gold, new(0, -0.02f, 0));
                    for (int i = 0; i < 6; i++) Add(Block(0.05f, 0.17f, 0.48f, 0.01f), Dark, new(-0.25f + 0.1f * i, 0.13f, 0));
                    foreach (float x in new[] { -0.42f, 0.42f }) Add(Block(0.05f, 0.03f, 0.22f, 0f), Lamp("6fd0ff"), new(x, -0.08f, 0));
                });
                break;
            case "explosive-charge":
                Group(new(-20, -24, 0), () =>
                {
                    Matter wrap = new("c9b48a", "a38d62") { Edge = "efdfba", Grain = 4f, Bump = 0.15f };
                    foreach (float z in new[] { -0.15f, 0.16f }) Add(Block(1.02f, 0.3f, 0.29f, 0.05f), wrap, new(0, 0, z));
                    foreach (float x in new[] { -0.33f, 0.33f }) { Add(Block(0.11f, 0.33f, 0.64f, 0.012f), rubber, new(x, 0, 0)); Add(Block(0.13f, 0.05f, 0.14f, 0.012f), Steel, new(x, 0.17f, -0.16f)); }
                    Add(Block(0.34f, 0.13f, 0.4f, 0.02f), Paint("b5332a", "7c1f1a"), new(0, 0.2f, 0));
                    Add(Rod(0.055f, 0.05f), Lamp("ffb13a"), new(0.07f, 0.28f, -0.08f));
                    Add(Rod(0.05f, 0.16f), Steel, new(-0.08f, 0.32f, 0.06f)); Add(Rod(0.03f, 0.1f), Copper, new(-0.08f, 0.44f, 0.06f));
                    Add(Swept(Enumerable.Range(0, 13).Select(i => i / 12f).Select(t => new Vector3(-0.08f - 0.36f * t, 0.48f + 0.16f * MathF.Sin(MathF.PI * t) - 0.3f * t * t, 0)).ToArray(), 0.035f, 0.035f, 0.01f), Paint("d8b02c", "9c7c18"), new(0, 0, 0.06f));
                });
                break;

            // ---- components
            case "control-unit":
                Group(new(0, 16, 0), () =>
                {
                    Case(1.04f, 0.72f, 0.66f, cream, Steel);
                    Add(Block(0.62f, 0.44f, 0.03f, 0.01f), Dark, new(0.14f, 0.04f, -0.335f)); Add(Block(0.54f, 0.36f, 0.03f, 0f), pane, new(0.14f, 0.04f, -0.342f));
                    foreach (var (i, n) in new[] { (0, 5), (1, 3), (2, 6), (3, 4), (4, 2) }) for (int k = 0; k < n; k++) Add(Block(0.07f, 0.035f, 0.01f, 0f), Lamp(k > 4 ? "ffb13a" : "5fe0b0"), new(0.34f - 0.1f * i, -0.1f + 0.052f * k, -0.36f));
                    foreach (var (y, c) in new[] { (0.18f, "5fe0b0"), (0.04f, "ffb13a"), (-0.1f, "6fd0ff") }) { Add(Rod(0.05f, 0.03f), Dark, new(-0.33f, y, -0.34f), new(90, 0, 0)); Add(Rod(0.035f, 0.045f), Lamp(c), new(-0.33f, y, -0.345f), new(90, 0, 0)); }
                    for (int i = 0; i < 8; i++) Add(Block(0.07f, 0.02f, 0.44f, 0f), pane, new(0.52f, -0.2f + 0.055f * i, 0));
                    for (int i = 0; i < 3; i++) { Add(Rod(0.075f, 0.08f), Steel, new(-0.28f + 0.28f * i, 0.39f, 0.05f)); Add(Rod(0.055f, 0.1f), gold, new(-0.28f + 0.28f * i, 0.4f, 0.05f)); }
                });
                break;
            case "power-unit":
                Group(new(0, 16, 0), () =>
                {
                    Group(Vector3.Zero, () => Case(1.04f, 0.44f, 0.76f, Paint("56606e", "3a424e"), Steel), new(0, -0.28f, 0));
                    foreach (float x in new[] { -0.26f, 0.26f }) foreach (float z in new[] { -0.17f, 0.18f }) Group(Vector3.Zero, () => { Coil(0.135f, 0.03f, 0.3f, 6, Copper); Add(Rod(0.1f, 0.44f), Dark, Vector3.Zero); Add(Turned((0.17f, 0.15f), (0.17f, 0.18f), (0.155f, 0.195f), (0f, 0.195f)), clay, Vector3.Zero); }, new(x, 0.1f, z));
                    foreach (float z in new[] { -0.17f, 0.18f }) { Add(Block(0.78f, 0.045f, 0.12f, 0.01f), Copper, new(0, 0.325f, z)); foreach (float x in new[] { -0.26f, 0.26f }) Bolt(new(x, 0.355f, z), 0.034f, Bright); }
                    Add(Block(0.4f, 0.2f, 0.03f, 0.01f), Dark, new(0.2f, -0.28f, -0.385f)); for (int k = 0; k < 5; k++) Add(Block(0.05f, 0.13f, 0.02f, 0f), Lamp(k < 4 ? "ffb13a" : "5a4526"), new(0.34f - 0.07f * k, -0.28f, -0.4f));
                    foreach (float y in new[] { -0.2f, -0.28f, -0.36f }) Add(Block(0.26f, 0.03f, 0.02f, 0f), pane, new(-0.28f, y, -0.382f));
                });
                break;
            case "thrust-assembly":
                Group(new(94, 14, 0), () =>
                {
                    Add(Block(1.2f, 0.12f, 0.66f, 0.03f), Steel, new(0, 0.42f, 0));
                    foreach (float x in new[] { -0.3f, 0.3f }) Group(Vector3.Zero, () =>
                    {
                        Nozzle(0.29f, 0.62f);
                        Add(Turned((0.17f, 0.6f), (0.26f, 0.6f), (0.27f, 0.61f), (0.27f, 0.73f), (0.26f, 0.74f), (0f, 0.74f)), rose, Vector3.Zero);
                        foreach (float y in new[] { 0.64f, 0.7f }) Ring(0.272f, 0.012f, Dark, new(0, y, 0));
                    }, new(x, -0.4f, 0));
                    foreach (float x in new[] { -0.52f, 0f, 0.52f }) foreach (float z in new[] { -0.25f, 0.25f }) Bolt(new(x, 0.49f, z), 0.04f, Bright);
                    Add(Block(0.3f, 0.14f, 0.3f, 0.03f), Dark, new(0, 0.54f, 0)); Add(Rod(0.07f, 0.14f), Copper, new(0, 0.65f, 0));
                });
                break;
            case "field-emitter":
                Add(Turned((0f, -0.62f), (0.44f, -0.62f), (0.46f, -0.6f), (0.46f, -0.48f), (0.44f, -0.46f), (0.34f, -0.46f), (0.32f, -0.42f), (0.3f, -0.28f), (0.24f, -0.24f), (0f, -0.24f)), Steel, Vector3.Zero);
                Coil(0.325f, 0.03f, 0.16f, 3, Copper, -0.36f);
                Round(6, 0.4f, _ => Bolt(new(0, -0.45f, 0), 0.032f, gold), 10f);
                Group(new(0, 20, 0), () => Add(Cut(Enumerable.Range(0, 6).SelectMany(i => { float a = MathF.Tau * (i + 0.5f) / 6f; Vector3 w = new(MathF.Cos(a), 0, MathF.Sin(a)); return new[] { (w, 0.2f), (w * 1.7f + Vector3.Up, 0.33f), (w * 1.7f + Vector3.Down, 0.28f) }; }), 0.012f, Vector3.One), new("8c3ff0", "4a16a0") { Edge = "f2d6ff", Lit = 0.4f, Grain = 1.3f, Bump = 0.05f, Rough = 0.06f, Metal = 0.5f }, new(0, 0.2f, 0)));
                for (int k = 0; k < 3; k++) Group(new(0, 25f + 120f * k, 0), () => { Add(Swept(Enumerable.Range(0, 17).Select(i => i / 16f).Select(t => new Vector3(0.28f + 0.2f * MathF.Sin(MathF.PI * MathF.Min(1f, t * 1.05f)) - 0.02f * t, -0.3f + 0.98f * t, 0)).ToArray(), 0.06f, 0.13f, 0.014f), Dark, Vector3.Zero); Add(Block(0.12f, 0.1f, 0.16f, 0.02f), gold, new(0.25f, 0.68f, 0)); });
                Ring(0.485f, 0.03f, star, new(0, 0.18f, 0));
                break;
            case "warp-coil":
                Group(new(-52, -20, 0), () =>
                {
                    Ring(0.46f, 0.15f, star, Vector3.Zero);
                    Round(10, 0.46f, k => { if (k % 2 == 0) { Ring(0.165f, 0.03f, Copper, new(0, 0, -0.045f), new(90, 0, 0)); Ring(0.165f, 0.03f, Copper, new(0, 0, 0.045f), new(90, 0, 0)); } else { Add(Turned((0.145f, -0.06f), (0.18f, -0.06f), (0.19f, -0.05f), (0.19f, 0.05f), (0.18f, 0.06f), (0.145f, 0.06f)), rose, Vector3.Zero, new(90, 0, 0)); Add(Turned((0.18f, -0.018f), (0.198f, -0.018f), (0.198f, 0.018f), (0.18f, 0.018f)), Dark, Vector3.Zero, new(90, 0, 0)); } });
                    Ring(0.27f, 0.022f, Lamp("9fe6ff"), Vector3.Zero);
                });
                break;
            case "fusion-core":
                Add(Ball(0.34f, 0.68f, 40), new("ffb25a", "ff5a12") { Lit = 0.95f, Bump = 0f, Grain = 3f }, Vector3.Zero);
                Ring(0.4f, 0.05f, Steel, Vector3.Zero, new Vector3(0, 0, 14));
                foreach (float k in new[] { 0f, 180f }) Group(new(0, 0, k), () => { Add(Turned((0f, 0.36f), (0.12f, 0.36f), (0.16f, 0.42f), (0.22f, 0.5f), (0.22f, 0.68f), (0.2f, 0.7f), (0f, 0.7f)), rose, Vector3.Zero); Ring(0.222f, 0.016f, Dark, new(0, 0.56f, 0)); Ring(0.222f, 0.016f, Dark, new(0, 0.63f, 0)); Add(Rod(0.09f, 0.06f), Copper, new(0, 0.72f, 0)); });
                Round(2, 0.54f, _ => { Add(Block(0.12f, 1.22f, 0.2f, 0.025f), cobalt, Vector3.Zero); foreach (float y in new[] { -0.55f, 0.55f }) { Add(Block(0.4f, 0.11f, 0.2f, 0.025f), cobalt, new(-0.2f, y, 0)); Bolt(new(0.05f, y, 0), 0.03f, Bright, new(0, 0, 90)); } }, -32f);
                break;
            case "voidglass-lens":
                Group(new(-68, -28, 0), () =>
                {
                    Add(Turned((0f, -0.12f), (0.2f, -0.105f), (0.36f, -0.06f), (0.45f, 0f), (0.36f, 0.06f), (0.2f, 0.105f), (0f, 0.12f)), new("3a2d86", "1a1244") { Stars = 1f, Rough = 0.4f, Bump = 0f, Grain = 1.4f }, Vector3.Zero);
                    Add(Turned((0.43f, -0.09f), (0.54f, -0.09f), (0.56f, -0.07f), (0.56f, 0.07f), (0.54f, 0.09f), (0.43f, 0.09f), (0.43f, -0.09f)), Steel, Vector3.Zero);
                    Ring(0.45f, 0.02f, brass, new(0, 0.085f, 0));
                    Round(3, 0.58f, _ => { Add(Block(0.16f, 0.12f, 0.22f, 0.025f), Dark, Vector3.Zero); Bolt(new(0.0f, 0.075f, 0), 0.04f, Bright); }, 20f);
                });
                break;
            case "storm-capacitor":
                Group(new(0, -28, 72), () =>
                {
                    Add(Ball(0.21f, 0.5f, 32), new("fff16a", "ffd91a") { Lit = 0.95f, Bump = 0f }, Vector3.Zero);
                    foreach (var (x, y, z) in new[] { (0.75f, 0.3f, -0.8f), (-0.85f, 0.4f, -0.6f), (-0.1f, -0.5f, -1f), (0.95f, -0.6f, -0.1f) }) Add(Rock(dice, new Vector3(0.09f, 0.1f, 0.09f), 12, 0.15f), new("454b5c", "2c313d") { Edge = "9aa3bb", Bump = 0.4f }, new Vector3(x, y, z).Normalized() * 0.17f);
                    Add(Rod(0.3f, 0.5f, 40), new("dbe9ee", "c2d6de") { Clear = 0.86f, Rough = 0.5f, Bump = 0f }, Vector3.Zero);
                    foreach (float k in new[] { 0f, 180f }) Group(new(0, 0, k), () =>
                    {
                        Add(Turned((0f, 0.25f), (0.34f, 0.25f), (0.355f, 0.265f), (0.355f, 0.315f), (0.34f, 0.33f), (0f, 0.33f)), Steel, Vector3.Zero);
                        Add(Rod(0.22f, 0.3f), Dark, new(0, 0.46f, 0)); Coil(0.25f, 0.04f, 0.24f, 3, Copper, 0.45f);
                        Add(Turned((0f, 0.58f), (0.32f, 0.58f), (0.335f, 0.595f), (0.335f, 0.635f), (0.32f, 0.65f), (0.14f, 0.65f), (0.14f, 0.7f), (0f, 0.7f)), Steel, Vector3.Zero);
                        Add(Rod(0.07f, 0.12f), Copper, new(0, 0.74f, 0));
                    });
                    Round(4, 0.325f, _ => Add(Rod(0.024f, 0.52f, 12), Bright, Vector3.Zero), 20f);
                });
                break;
            case "rimefire-injector":
                Group(new(100, 34, 0), () =>
                {
                    Nozzle(0.42f, 0.72f);
                    Add(Turned((0.17f, 0.7f), (0.33f, 0.7f), (0.345f, 0.715f), (0.345f, 0.765f), (0.33f, 0.78f), (0f, 0.78f)), Steel, Vector3.Zero);
                    Round(3, 0.29f, _ => Add(Block(0.05f, 0.5f, 0.09f, 0.012f), Dark, new(0, 0.98f, 0)), 30f);
                    Add(Turned((0f, 1.2f), (0.33f, 1.2f), (0.345f, 1.215f), (0.345f, 1.265f), (0.33f, 1.28f), (0f, 1.28f)), Steel, Vector3.Zero);
                    Group(new(0, 15, 0), () => Add(Cut(Enumerable.Range(0, 6).Select(i => (new Vector3(MathF.Cos(MathF.Tau * i / 6f), 0, MathF.Sin(MathF.Tau * i / 6f)), 0.18f)).Concat(new[] { (Vector3.Up, 1.2f), (Vector3.Down, -0.78f) }), 0.014f, Vector3.One), new("4b95ff", "1c55dc") { Edge = "bfe2ff", Lit = 0.45f, Rough = 0.5f, Grain = 1.3f, Bump = 0.04f }, Vector3.Zero));
                    Add(Rod(0.06f, 0.2f), Copper, new(0.12f, 1.36f, 0)); Add(Rod(0.06f, 0.2f), Copper, new(-0.12f, 1.36f, 0));
                });
                break;
            case "charge-plating":
                Tilted(() =>
                {
                    Add(Block(1.06f, 0.08f, 1.06f, 0.02f), gravium, new(0, -0.09f, 0));
                    Add(Block(0.98f, 0.05f, 0.98f, 0f), Lamp("35c9ff"), new(0, -0.045f, 0));
                    foreach (var (q, r) in Enumerable.Range(-3, 7).SelectMany(q => Enumerable.Range(-3, 7).Select(r => (q, r))))
                    {
                        float x = 0.2f * (q + r / 2f), z = 0.174f * r;
                        if (MathF.Abs(x) > 0.44f || MathF.Abs(z) > 0.44f || MathF.Abs(x) > 0.35f && MathF.Abs(z) > 0.35f) continue; // (the corners are the brackets')
                        Add(Cut(Enumerable.Range(0, 6).Select(i => (new Vector3(MathF.Cos(MathF.Tau * i / 6f), 0, MathF.Sin(MathF.Tau * i / 6f)), 0.088f)).Concat(new[] { (Vector3.Up, 0.05f), (Vector3.Down, 0.03f) }), 0.014f, Vector3.One), gravium with { Base = "6b56b8", Dark = "443386" }, new(x, 0.02f, z));
                    }
                    foreach (float x in new[] { -0.47f, 0.47f }) foreach (float z in new[] { -0.47f, 0.47f }) { Add(Block(0.17f, 0.15f, 0.17f, 0.02f), Dark, new(x, -0.02f, z)); Bolt(new(x, 0.065f, z), 0.034f, Bright); }
                });
                break;
            case "force-field-t1" or "force-field-t2" or "force-field-t3":
                int tier = id[^1] - '0';
                float high = tier == 1 ? 0.6f : 0.92f, mid = high / 2f - 0.44f;
                Group(new(0, 22, 0), () =>
                {
                    Add(Block(1.24f, 0.16f, 0.42f, 0.03f), Steel, new(0, -0.5f, 0));
                    foreach (float x in new[] { -0.5f, 0.5f })
                    {
                        Add(Block(0.2f, high, 0.28f, 0.03f), tier == 3 ? Dark : Steel, new(x, mid, 0));
                        for (int i = 0; i < 2 + 2 * tier; i++) Add(Block(0.214f, 0.03f, 0.294f, 0.006f), tier == 3 ? gold : Copper, new(x, -0.3f + (high - 0.22f) * (i + 0.5f) / (2 + 2 * tier), 0));
                        if (tier > 1) Add(Block(0.24f, 0.1f, 0.32f, 0.03f), Dark, new(x, 0.5f, 0));
                        Add(Block(0.03f, high - 0.18f, 0.06f, 0f), Lamp("8fe0ff"), new(x - MathF.Sign(x) * 0.105f, mid, 0));
                        if (tier == 3) Add(Crystal(dice, 0.08f, 0.24f), new("8c3ff0", "4a16a0") { Edge = "f2d6ff", Lit = 0.4f }, new(x, 0.54f, 0));
                    }
                    Add(Block(0.78f, high - 0.14f, 0.02f, 0f), new("46b4ff", "2a86e0") { Edge = "bfeaff", Clear = 0.5f, Lit = 0.5f, Bump = 0f, Rough = 0.8f }, new(0, mid, 0));
                    for (int i = 0; i < tier; i++) Add(Block(0.09f, 0.09f, 0.02f, 0f), Lamp("ffb13a"), new(0.14f * (i - (tier - 1) / 2f), -0.5f, -0.215f));
                });
                break;

            // ---- things used up
            case "medkit":
                Group(new(0, 18, 0), () =>
                {
                    Matter white = Paint("f2f1ec", "e2e0d8"), green = Paint("2f7d5a", "1c5a3e");
                    Add(Block(1.06f, 0.36f, 0.62f, 0.05f), white, new(0, -0.19f, 0)); Add(Block(1.06f, 0.34f, 0.62f, 0.05f), white, new(0, 0.17f, 0));
                    Add(Block(1.02f, 0.03f, 0.58f, 0f), rubber, Vector3.Zero);
                    Add(Block(0.13f, 0.4f, 0.03f, 0f), green, new(0, 0.0f, -0.312f)); Add(Block(0.4f, 0.13f, 0.034f, 0f), green, new(0, 0.0f, -0.312f));
                    foreach (float x in new[] { -0.38f, 0.38f }) { Add(Block(0.12f, 0.18f, 0.05f, 0.015f), Steel, new(x, 0.0f, -0.32f)); foreach (float z in new[] { -0.28f, 0.28f }) Add(Block(0.12f, 0.73f, 0.08f, 0.02f), rubber, new(x * 1.32f, 0, z)); }
                    Add(Swept(Enumerable.Range(0, 13).Select(i => MathF.PI * i / 12f).Select(a => new Vector3(0.2f * MathF.Cos(a), 0.12f * MathF.Sqrt(MathF.Max(0f, MathF.Sin(a))), 0)).ToArray(), 0.05f, 0.1f, 0.012f), rubber, new(0, 0.34f, 0));
                });
                break;
            case "biofuel":
                Group(new(0, 24, 0), () =>
                {
                    Matter can = Paint("5f8f3a", "3e6424");
                    Add(Cut(new[] { (Vector3.Right, 0.38f), (Vector3.Left, 0.38f), (Vector3.Up, 0.5f), (Vector3.Down, 0.5f), (Vector3.Forward, 0.2f), (Vector3.Back, 0.2f), (new Vector3(1, 1, 0), 0.52f), (new Vector3(-1, -1, 0), 0.6f), (new Vector3(1, -1, 0), 0.6f) }, 0.03f, Vector3.One), can, Vector3.Zero);
                    foreach (float r in new[] { 42f, -42f }) Add(Block(0.05f, 0.62f, 0.42f, 0.015f), can with { Base = "74a84a" }, new(0.03f, -0.1f, 0), new(0, 0, r));
                    Add(Block(0.09f, 0.7f, 0.43f, 0.01f), Dark, new(-0.29f, -0.03f, 0)); Add(Block(0.055f, 0.62f, 0.44f, 0f), new("c9e84a", "8fb524") { Lit = 0.5f, Bump = 0f }, new(-0.29f, -0.03f, 0));
                    foreach (float z in new[] { -0.1f, 0f, 0.1f }) Add(Swept(new Vector3[] { new(0.12f, 0.5f, 0), new(0.1f, 0.62f, 0), new(0.04f, 0.65f, 0), new(-0.16f, 0.65f, 0), new(-0.22f, 0.62f, 0), new(-0.24f, 0.5f, 0) }, 0.045f, 0.05f, 0.01f), can, new(0, 0, z));
                    Add(Rod(0.09f, 0.14f), Steel, new(0.32f, 0.46f, 0), new(0, 0, -45)); Add(Rod(0.115f, 0.1f, 12), Dark, new(0.39f, 0.53f, 0), new(0, 0, -45));
                });
                break;
            case "energy-cell":
                foreach (var (x, z, t) in new[] { (-0.2f, 0.12f, 20f), (0.24f, -0.14f, -10f) }) Group(new(0, t, 0), () =>
                {
                    Add(Turned((0f, -0.5f), (0.21f, -0.5f), (0.23f, -0.48f), (0.23f, 0.4f), (0.21f, 0.42f), (0f, 0.42f)), new("2f343d", "20242b") { Edge = "6c7686", Bump = 0.05f }, Vector3.Zero);
                    foreach (var (a, b) in new[] { (-0.51f, -0.36f), (0.28f, 0.43f) }) Add(Turned((0f, a), (0.225f, a), (0.245f, a + 0.02f), (0.245f, b - 0.02f), (0.225f, b), (0f, b)), Copper, Vector3.Zero);
                    Add(Turned((0f, 0.43f), (0.1f, 0.43f), (0.1f, 0.5f), (0.085f, 0.515f), (0f, 0.515f)), Bright, Vector3.Zero);
                    Group(new(0, 125, 0), () => { Add(Block(0.05f, 0.5f, 0.15f, 0.01f), Dark, new(0.21f, -0.04f, 0)); for (int k = 0; k < 5; k++) Add(Block(0.02f, 0.07f, 0.1f, 0f), Lamp("7dff6a"), new(0.236f, -0.22f + 0.09f * k, 0)); });
                }, new(x, 0, z));
                break;
            case "warp-cell":
                Group(new(0, 0, -22), () =>
                {
                    Group(new(0, 20, 0), () => Add(Cut(Enumerable.Range(0, 5).SelectMany(i => { Vector3 w = new(MathF.Cos(MathF.Tau * i / 5f), 0, MathF.Sin(MathF.Tau * i / 5f)); return new[] { (w, 0.13f), (w * 1.6f + Vector3.Up, 0.24f), (w * 1.6f + Vector3.Down, 0.24f) }; }), 0.012f, Vector3.One), new("3fc6c0", "17757c") { Edge = "c8fffa", Lit = 0.5f, Grain = 1.6f, Bump = 0.05f }, Vector3.Zero));
                    Add(Rod(0.22f, 0.72f, 40), new("d3eef0", "b8dde0") { Clear = 0.86f, Rough = 0.5f, Bump = 0f }, Vector3.Zero);
                    foreach (float k in new[] { 0f, 180f }) Group(new(0, 0, k), () => { Add(Turned((0f, 0.34f), (0.25f, 0.34f), (0.265f, 0.355f), (0.265f, 0.52f), (0.24f, 0.55f), (0.15f, 0.55f), (0.13f, 0.6f), (0f, 0.6f)), star, Vector3.Zero); Ring(0.267f, 0.014f, Dark, new(0, 0.4f, 0)); Ring(0.267f, 0.014f, Dark, new(0, 0.47f, 0)); });
                    Round(3, 0.235f, _ => Add(Rod(0.02f, 0.7f, 12), Bright, Vector3.Zero), 50f);
                });
                break;
            case "fuel-pack" or "large-fuel-pack":
                bool large = id == "large-fuel-pack";
                void Pack()
                {
                    Matter burn = new("d3c23a", "8f7d22") { Edge = "fbf3a0", Bump = 0.55f, Grain = 5f, Flecks = 11f, Vein = "f8f2a6" };
                    for (int x = 0; x < 3; x++) for (int y = 0; y < 2; y++) Add(Block(0.3f, 0.21f, 0.5f, 0.03f), burn, new(-0.31f + 0.31f * x, -0.11f + 0.22f * y, 0));
                    foreach (float x in new[] { -0.31f, 0.31f }) { Add(Block(0.09f, 0.47f, 0.53f, 0.01f), rubber, new(x, 0, 0)); Add(Block(0.12f, 0.1f, 0.04f, 0.01f), Steel, new(x, 0.02f, -0.27f)); }
                }
                if (!large) Group(new(0, 24, 0), () => { Pack(); Add(Block(0.62f, 0.03f, 0.09f, 0.008f), rubber, new(0, 0.26f, 0)); });
                else Group(new(0, 24, 0), () =>
                {
                    foreach (float y in new[] { -0.25f, 0.24f }) foreach (float z in new[] { -0.27f, 0.27f }) Group(Vector3.Zero, Pack, new(0, y, z));
                    Matter tray = Paint("4d5866", "343c48");
                    Add(Block(1.16f, 0.1f, 1.24f, 0.03f), tray, new(0, -0.53f, 0)); Add(Block(1.16f, 0.09f, 1.24f, 0.03f), tray, new(0, 0.51f, 0));
                    foreach (float x in new[] { -0.54f, 0.54f }) foreach (float z in new[] { -0.58f, 0.58f }) Add(Block(0.1f, 1.02f, 0.1f, 0.02f), tray, new(x, 0, z));
                    foreach (float z in new[] { -0.2f, 0.2f }) Add(Block(0.06f, 0.14f, 0.06f, 0.01f), Steel, new(0, 0.6f, z)); Add(Rod(0.04f, 0.5f), rubber, new(0, 0.68f, 0), new(90, 0, 0));
                });
                break;
            case "fusion-cell":
                Add(Rod(0.27f, 0.6f, 40), new("ffb25a", "ff5a12") { Lit = 0.95f, Bump = 0f, Grain = 3f }, Vector3.Zero);
                foreach (float y in new[] { -0.16f, 0f, 0.16f }) Add(Turned((0.27f, y - 0.035f), (0.35f, y - 0.035f), (0.36f, y - 0.025f), (0.36f, y + 0.025f), (0.35f, y + 0.035f), (0.27f, y + 0.035f)), rose, Vector3.Zero);
                foreach (float k in new[] { 0f, 180f }) Group(new(k, 0, 0), () => { Add(Turned((0.2f, 0.28f), (0.4f, 0.28f), (0.42f, 0.3f), (0.42f, 0.48f), (0.4f, 0.5f), (0.3f, 0.5f), (0.28f, 0.56f), (0f, 0.56f)), Dark, Vector3.Zero); Ring(0.42f, 0.018f, Steel, new(0, 0.34f, 0)); Ring(0.42f, 0.018f, Steel, new(0, 0.44f, 0)); });
                Round(4, 0.385f, _ => { Add(Block(0.07f, 0.72f, 0.13f, 0.015f), Steel, Vector3.Zero); foreach (float y in new[] { -0.31f, 0.31f }) Bolt(new(0.045f, y, 0), 0.028f, Bright, new(0, 0, 90)); }, 30f);
                Add(Rod(0.11f, 0.08f), Copper, new(0, 0.6f, 0));
                break;
            case "trail-ration":
                // A pressed bar with its foil torn back.
                Group(new(-26, -28, 14), () =>
                {
                    Matter bar = new("a9743c", "6f4720") { Edge = "e0b274", Grain = 6f, Bump = 0.9f, Flecks = 13f, Vein = "f0d9a0" }, foil = Metal("b0492f", "7a2e1c", "ffc3a8") with { Bump = 0.6f, Grain = 5f, Streak = 0f };
                    Add(Block(0.62f, 0.21f, 0.4f, 0.03f), bar, new(0.36f, 0, 0));
                    foreach (float x in new[] { 0.21f, 0.41f }) Add(Block(0.02f, 0.216f, 0.406f, 0f), new("5e3c1a", "4a2e14"), new(x, 0, 0));
                    Add(Block(0.76f, 0.25f, 0.45f, 0.035f), foil, new(-0.26f, 0, 0));
                    Add(Block(0.14f, 0.03f, 0.48f, 0f), foil, new(-0.7f, 0, 0));
                    for (int i = 0; i < 6; i++) Add(Rock(dice, new(0.09f, 0.05f, 0.06f), 7), foil, new(0.13f, 0.12f - 0.24f * (i % 2), -0.18f + 0.07f * i), new(R(dice, -30, 30), 0, 24f - 48f * (i % 2)));
                    Add(Block(0.34f, 0.256f, 0.456f, 0.03f), cream, new(-0.3f, 0, 0));
                });
                break;
            case "ration-paste":
                Group(new(0, -34, 0), () => Group(new(-14, 0, -32), () =>
                {
                    Matter tube = Metal("c9d0d6", "a4adb6", "ffffff") with { Bump = 0.2f };
                    // (Round at the shoulder, pressed flat at the crimp and wider there, as far round all the way down.)
                    ArrayMesh Sleeve(float from, float to, float over)
                    {
                        const int Rows = 14, Sides = 40;
                        Vector3 At(int row, int k)
                        {
                            float y = float.Lerp(from, to, row / (float)Rows), a = MathF.Tau * k / Sides, flat = Math.Clamp((0.3f - y) / 0.82f, 0f, 1f);
                            flat *= flat * (3f - 2f * flat);
                            return new((float.Lerp(0.255f, 0.35f, flat) + over) * MathF.Cos(a), y, (float.Lerp(0.255f, 0.028f, flat) + over) * MathF.Sin(a));
                        }
                        Vector3 N(int row, int k)
                        {
                            Vector3 n = (At(row, k + 1) - At(row, k - 1)).Cross(At(Math.Min(row + 1, Rows), k) - At(Math.Max(row - 1, 0), k)).Normalized();
                            return n.Dot(new(At(row, k).X, 0f, At(row, k).Z)) < 0f ? -n : n;
                        }
                        var tool = new SurfaceTool();
                        tool.Begin(Mesh.PrimitiveType.Triangles);
                        for (int row = 0; row < Rows; row++) for (int k = 0; k < Sides; k++) Face(tool, new[] { At(row, k), At(row, k + 1), At(row + 1, k + 1), At(row + 1, k) }, new[] { N(row, k), N(row, k + 1), N(row + 1, k + 1), N(row + 1, k) }, false);
                        return tool.Commit();
                    }
                    Add(Sleeve(-0.52f, 0.36f, 0f), tube, Vector3.Zero);
                    Add(Sleeve(-0.3f, 0.2f, 0.004f), Paint("c9772f", "a85f20"), Vector3.Zero);
                    Add(Sleeve(-0.12f, 0.02f, 0.008f), cream, Vector3.Zero);
                    Add(Turned((0.24f, 0.35f), (0.24f, 0.37f), (0.12f, 0.46f), (0.12f, 0.5f), (0f, 0.5f)), tube, Vector3.Zero);
                    Add(Turned((0f, 0.49f), (0.15f, 0.49f), (0.155f, 0.5f), (0.13f, 0.7f), (0.12f, 0.71f), (0f, 0.71f)), Paint("e8e4d8", "cfcabb"), Vector3.Zero);
                    Round(14, 0.142f, _ => Add(Block(0.016f, 0.18f, 0.014f, 0f), Paint("cfcabb", "bdb8a8"), new(0, 0.6f, 0)));
                    Add(Block(0.72f, 0.12f, 0.07f, 0.012f), tube, new(0, -0.55f, 0));
                    foreach (float y in new[] { -0.58f, -0.55f, -0.52f }) Add(Block(0.7f, 0.012f, 0.08f, 0f), Dark, new(0, y, 0));
                }));
                break;
            case "meal":
                Group(new(-26, -18, 0), () =>
                {
                    Matter tray = Metal("a9b1ba", "7b838d", "f2f6fa") with { Streak = 0.4f };
                    Add(Block(1.2f, 0.1f, 0.86f, 0.03f), tray, Vector3.Zero);
                    foreach (var (x, z, a, b) in new[] { (0f, -0.4f, 1.2f, 0.05f), (0f, 0.4f, 1.2f, 0.05f), (-0.575f, 0f, 0.05f, 0.86f), (0.575f, 0f, 0.05f, 0.86f), (-0.08f, 0f, 0.04f, 0.8f), (-0.33f, 0.02f, 0.5f, 0.04f) }) Add(Block(a, 0.09f, b, 0.014f), tray, new(x, 0.08f, z));
                    Add(Cut(Enumerable.Range(0, 14).Select(i => { float a = MathF.Tau * i / 14f; return (new Vector3(MathF.Cos(a), 0, MathF.Sin(a)), 0.24f + 0.03f * MathF.Sin(a * 2f)); }).Concat(new[] { (Vector3.Up, 0.09f), (Vector3.Down, 0.05f) }), 0.03f, new Vector3(1, 1, 1.1f)), new("9a5a30", "643618") { Edge = "c98a55", Bump = 0.6f, Grain = 5f, Vein = "4e2a12", Veins = 0.4f }, new(0.25f, 0.1f, 0));
                    for (int i = 0; i < 26; i++) Add(Ball(0.05f, 0.1f, 12), new("7fb93a", "54852a") { Edge = "c6ea86", Bump = 0.05f }, new(-0.33f + R(dice, -0.18f, 0.18f), 0.09f + R(dice, 0f, 0.06f), 0.21f + R(dice, -0.12f, 0.12f)));
                    Add(Rock(dice, new(0.2f, 0.1f, 0.15f), 24, 0.14f), new("f0e2b6", "d6c288") { Edge = "fffbe6", Bump = 0.3f, Grain = 4f }, new(-0.33f, 0.09f, -0.19f));
                    Add(Block(0.07f, 0.04f, 0.06f, 0.012f), new("ffe06a", "f0c23a"), new(-0.31f, 0.2f, -0.2f), new(0, 20, 6));
                });
                break;
            case "meat-meal":
                // A steak on its bone, its rim of fat round it, on a dark plate: round, where the other meal has a tray.
                Group(new(-34, -18, 0), () =>
                {
                    Matter slate = Paint("3a414a", "262b32"), fat = new("ecd2a4", "cfa874") { Edge = "fff0d2", Bump = 0.12f, Grain = 4f }, meat = new("8f4326", "5c2614") { Edge = "c47a4e", Bump = 0.4f, Grain = 5f },
                        bone = new("f3ead6", "d3c4a2") { Edge = "ffffff", Bump = 0.1f, Grain = 5f }, bean = new("7fb93a", "54852a") { Edge = "c6ea86", Bump = 0.05f };
                    Add(Turned((0f, -0.05f), (0.4f, -0.05f), (0.62f, 0.03f), (0.64f, 0.055f), (0.61f, 0.06f), (0.46f, 0.005f), (0f, 0.005f)), slate, Vector3.Zero);
                    IEnumerable<(Vector3, float)> Slab(float grow, float top) => Enumerable.Range(0, 22).Select(i => { float a = MathF.Tau * i / 22f; return (new Vector3(MathF.Cos(a), 0, MathF.Sin(a)), grow + 0.34f + 0.07f * MathF.Cos(a) + 0.035f * MathF.Sin(a * 2f + 0.6f)); }).Concat(new[] { (Vector3.Up, top), (Vector3.Down, 0.06f) });
                    Vector3 on = new(-0.03f, 0.075f, 0.08f);
                    Add(Cut(Slab(0.02f, 0.05f), 0.02f, Vector3.One), fat, on);
                    Add(Cut(Slab(0f, 0.11f), 0.03f, Vector3.One), meat, on);
                    foreach (var (x, long_) in new[] { (-0.15f, 0.32f), (0.01f, 0.44f), (0.17f, 0.34f) }) Add(Block(0.035f, 0.012f, long_, 0.004f), new("3a1a10", "24100a"), on + new Vector3(x + 0.03f, 0.112f, 0), new(0, 24, 0));
                    Group(new(0, 38, 0), () =>
                    {
                        Add(Rod(0.055f, 0.5f, 20, 0.045f), bone, new(-0.5f, 0.05f, 0), new(0, 0, 90));
                        foreach (float z in new[] { -0.05f, 0.05f }) Add(Ball(0.075f, 0.14f), bone, new(-0.76f, 0.05f, z));
                    }, on);
                    for (int i = 0; i < 7; i++) Add(Rod(0.03f, R(dice, 0.34f, 0.46f), 12), bean, new(0.12f + R(dice, -0.05f, 0.05f), 0.05f + 0.022f * (i % 3), -0.44f + 0.035f * (i % 4)), new(0, R(dice, -14f, 14f), 90));
                });
                break;
            case "long-haul-ration":
                Add(Turned((0f, -0.42f), (0.42f, -0.42f), (0.45f, -0.4f), (0.45f, -0.37f), (0.43f, -0.35f), (0.43f, 0.35f), (0.45f, 0.37f), (0.45f, 0.4f), (0.42f, 0.42f), (0.4f, 0.42f), (0.39f, 0.39f), (0f, 0.39f)), Bright, Vector3.Zero);
                Add(Turned((0.434f, -0.29f), (0.438f, -0.28f), (0.438f, 0.28f), (0.434f, 0.29f)), Paint("2f6466", "1e4648"), Vector3.Zero);
                foreach (float y in new[] { -0.17f, 0.17f }) Add(Turned((0.438f, y - 0.03f), (0.442f, y - 0.025f), (0.442f, y + 0.025f), (0.438f, y + 0.03f)), cream, Vector3.Zero);
                Ring(0.32f, 0.012f, Steel, new(0, 0.39f, 0)); Ring(0.12f, 0.025f, Steel, new(0.12f, 0.43f, -0.12f), new(6, 0, 0)); Add(Block(0.14f, 0.03f, 0.14f, 0.01f), Steel, new(0.2f, 0.42f, -0.24f), new(0, 40, 0));
                break;
            case "patch-kit":
                // Wound patches: a roll of bandage and two sticking plasters.
                Group(new(-24, -24, 0), () =>
                {
                    Matter linen = new("f4f1e8", "e4dfd0") { Edge = "ffffff", Grain = 9f, Bump = 0.12f }, skin = new("dfa77c", "bd845a") { Edge = "f6cfae", Grain = 6f, Bump = 0.15f };
                    Group(new(0, 0, 90), () => { Add(Turned((0.07f, -0.24f), (0.3f, -0.24f), (0.32f, -0.22f), (0.32f, 0.22f), (0.3f, 0.24f), (0.07f, 0.24f)), linen, Vector3.Zero); foreach (float r in new[] { 0.12f, 0.18f, 0.24f, 0.29f }) foreach (float y in new[] { -0.24f, 0.24f }) Ring(r, 0.01f, new("b7b09a", "a29b86"), new(0, y, 0)); }, new(0.2f, 0.12f, 0.24f));
                    foreach (var (x, y, z, t) in new[] { (-0.2f, -0.16f, -0.12f, 28f), (0.16f, -0.12f, -0.34f, -16f) }) Group(new(0, t, 0), () => { Add(Block(0.98f, 0.045f, 0.32f, 0.02f), skin, Vector3.Zero); foreach (float a in new[] { -0.49f, 0.49f }) Add(Rod(0.16f, 0.045f, 28), skin, new(a, 0, 0)); Add(Block(0.36f, 0.06f, 0.3f, 0.012f), linen, Vector3.Zero); for (int i = 0; i < 3; i++) for (int k = 0; k < 2; k++) foreach (float s in new[] { -1f, 1f }) Add(Rod(0.016f, 0.05f, 10), new("8a5838", "8a5838"), new(s * (0.27f + 0.09f * i), 0, -0.05f + 0.1f * k)); }, new(x, y, z));
                });
                break;
            case "air-cell":
                Group(new(0, 20, -14), () =>
                {
                    Matter blue = Paint("3a7fc0", "24568a");
                    Add(Turned((0f, -0.66f), (0.2f, -0.65f), (0.28f, -0.6f), (0.3f, -0.52f), (0.3f, 0.2f), (0.27f, 0.32f), (0.2f, 0.41f), (0.12f, 0.45f), (0.12f, 0.48f), (0f, 0.48f)), blue, Vector3.Zero);
                    Add(Turned((0.301f, -0.08f), (0.306f, -0.07f), (0.306f, 0.13f), (0.301f, 0.14f)), cream, Vector3.Zero);
                    Add(Turned((0.28f, -0.68f), (0.32f, -0.68f), (0.33f, -0.67f), (0.33f, -0.5f), (0.32f, -0.49f), (0.3f, -0.49f)), rubber, Vector3.Zero);
                    Add(Rod(0.1f, 0.14f), brass, new(0, 0.54f, 0)); Add(Rod(0.06f, 0.36f), brass, new(0.02f, 0.6f, 0), new(0, 0, 90));
                    Add(Flat(Gear(8, 0.13f, 0.03f), 0.06f), Paint("b5332a", "7c1f1a"), new(0, 0.7f, 0));
                    Add(Rod(0.12f, 0.07f, 30), Steel, new(-0.18f, 0.6f, -0.08f), new(90, 0, 0)); Add(Rod(0.1f, 0.075f, 30), clay, new(-0.18f, 0.6f, -0.082f), new(90, 0, 0)); Add(Block(0.014f, 0.08f, 0.01f, 0f), Lamp("c1121f"), new(-0.165f, 0.62f, -0.125f), new(0, 0, -30));
                });
                break;

            // ---- ammunition
            case "pistol-rounds":
                Group(new(0, 20, 0), () =>
                {
                    Matter card = new("8c6a45", "694c2e") { Edge = "bb9468", Grain = 5f, Bump = 0.2f };
                    for (int x = 0; x < 5; x++) for (int z = 0; z < 3; z++) Group(Vector3.Zero, () => Shot(0.085f, 0.3f, 0.085f, 0.16f, Copper), new(-0.4f + 0.2f * x, -0.24f, -0.2f + 0.2f * z));
                    Add(Block(1.08f, 0.05f, 0.68f, 0.01f), card, new(0, -0.27f, 0));
                    foreach (float k in new[] { -1f, 1f }) { Add(Block(1.08f, 0.26f, 0.04f, 0.008f), card, new(0, -0.14f, k * 0.33f)); Add(Block(0.04f, 0.26f, 0.68f, 0.008f), card, new(k * 0.53f, -0.14f, 0)); }
                });
                Group(new(90, -60, 0), () => Shot(0.085f, 0.3f, 0.085f, 0.16f, Copper), new(0.1f, -0.2f, -0.56f));
                break;
            case "belt-12mm":
                for (int i = 0; i < 9; i++)
                {
                    float t = i / 8f - 0.5f;
                    Group(new(0, 0, -28f * t), () =>
                    {
                        Shot(0.078f, 0.74f, 0.05f, 0.32f, i % 4 == 2 ? Paint("c03a2a", "8a2216") : Copper);
                        foreach (float y in new[] { 0.2f, 0.5f }) Add(Turned((0.08f, y - 0.05f), (0.093f, y - 0.05f), (0.093f, y + 0.05f), (0.08f, y + 0.05f)), Dark, Vector3.Zero);
                        if (i < 8) foreach (float y in new[] { 0.2f, 0.5f }) Add(Block(0.12f, 0.06f, 0.05f, 0.01f), Dark, new(0.095f, y, 0.05f));
                    }, new(1.42f * t, -0.5f - 0.42f * t * t, 0.1f * t));
                }
                break;
            case "shells-40mm":
                for (int i = 0; i < 4; i++) Group(Vector3.Zero, () => { Shot(0.15f, 0.72f, 0.115f, 0.42f, Paint("5d6a3c", "3f4a28")); Add(Turned((0.105f, 0.92f), (0.112f, 0.93f), (0.106f, 1f), (0.1f, 1f)), Paint("f0b428", "c88f14"), Vector3.Zero); Add(Turned((0.111f, 0.83f), (0.117f, 0.84f), (0.117f, 0.88f), (0.111f, 0.89f)), Copper, Vector3.Zero); }, new(-0.49f + 0.325f * i, -0.6f, 0));
                foreach (float k in new[] { -1f, 1f }) Add(Block(1.36f, 0.1f, 0.035f, 0.01f), Dark, new(0, -0.42f, k * 0.165f));
                foreach (float x in new[] { -0.67f, 0.67f }) Add(Block(0.035f, 0.1f, 0.36f, 0.01f), Dark, new(x, -0.42f, 0));
                break;
            case "rocket":
                Group(new(0, -26, -48), () =>
                {
                    Add(Turned((0f, -0.6f), (0.12f, -0.6f), (0.15f, -0.56f), (0.15f, 0.3f), (0.15f, 0.34f), (0f, 0.34f)), Paint("cfd3d0", "a4a9a6"), Vector3.Zero);
                    Add(Turned((0.15f, 0.34f), (0.17f, 0.36f), (0.17f, 0.5f), (0.15f, 0.64f), (0.11f, 0.77f), (0.05f, 0.87f), (0f, 0.9f)), Paint("b5332a", "7c1f1a"), Vector3.Zero);
                    Add(Rod(0.036f, 0.1f), Bright, new(0, 0.91f, 0));
                    foreach (var (y, c) in new[] { (0.2f, "f4a100"), (0.1f, "33363c") }) Add(Turned((0.151f, y - 0.035f), (0.155f, y - 0.03f), (0.155f, y + 0.03f), (0.151f, y + 0.035f)), Paint(c, c), Vector3.Zero);
                    Round(4, 0f, _ => Add(Cut(new[] { (Vector3.Right, 0.36f), (Vector3.Left, -0.13f), (new Vector3(1, 0.9f, 0), 0.02f), (Vector3.Down, 0.66f), (Vector3.Forward, 0.016f), (Vector3.Back, 0.016f) }, 0.005f, Vector3.One), Dark, Vector3.Zero), 20f);
                    Add(Turned((0.13f, -0.74f), (0.1f, -0.6f), (0f, -0.6f)), Metal("6e5a50", "44362f", "c9a892"), Vector3.Zero);
                });
                break;
            case "artillery-shell":
                Group(new(0, 0, -10), () =>
                {
                    Add(Turned((0f, -0.72f), (0.28f, -0.72f), (0.31f, -0.69f), (0.31f, -0.62f), (0.27f, -0.6f), (0.27f, -0.57f), (0.3f, -0.55f), (0.3f, -0.02f), (0f, -0.02f)), brass, Vector3.Zero);
                    Add(Turned((0.28f, -0.03f), (0.28f, 0.24f), (0.265f, 0.38f), (0.22f, 0.54f), (0.15f, 0.68f), (0.09f, 0.77f), (0f, 0.77f)), Paint("56633f", "3a452a"), Vector3.Zero);
                    foreach (float y in new[] { 0.04f, 0.1f }) Add(Turned((0.279f, y - 0.022f), (0.292f, y - 0.018f), (0.292f, y + 0.018f), (0.279f, y + 0.022f)), Copper, Vector3.Zero);
                    Add(Turned((0.279f, 0.2f), (0.284f, 0.21f), (0.284f, 0.25f), (0.275f, 0.27f)), Paint("f4a100", "c07c00"), Vector3.Zero);
                    Add(Turned((0.092f, 0.75f), (0.095f, 0.8f), (0.06f, 0.88f), (0.045f, 0.92f), (0f, 0.92f)), Bright, Vector3.Zero);
                });
                break;
            case "plasma-charge":
                foreach (var (at, t) in new[] { (new Vector3(-0.24f, 0f, 0.14f), 8f), (new Vector3(0.24f, -0.02f, -0.14f), -8f) }) Group(new(0, 0, t), () =>
                {
                    Add(Turned((0f, -0.36f), (0.15f, -0.36f), (0.15f, 0.2f), (0.12f, 0.36f), (0.05f, 0.48f), (0f, 0.5f)), new("ff8ad0", "d92a8a") { Lit = 0.95f, Bump = 0f, Grain = 3f }, Vector3.Zero);
                    Add(Turned((0f, -0.66f), (0.18f, -0.66f), (0.2f, -0.64f), (0.2f, -0.38f), (0.18f, -0.36f), (0f, -0.36f)), Dark, Vector3.Zero);
                    foreach (float y in new[] { -0.58f, -0.5f }) Ring(0.2f, 0.014f, Copper, new(0, y, 0));
                    foreach (float y in new[] { -0.2f, 0f, 0.2f }) Add(Turned((0.15f, y - 0.03f), (0.19f, y - 0.03f), (0.2f, y - 0.02f), (0.2f, y + 0.02f), (0.19f, y + 0.03f), (0.15f, y + 0.03f)), rose, Vector3.Zero);
                    Round(3, 0.2f, _ => Add(Block(0.035f, 0.78f, 0.05f, 0.01f), Steel, new(0, 0, 0)), 40f);
                    Add(Turned((0.13f, 0.38f), (0.2f, 0.38f), (0.2f, 0.44f), (0.1f, 0.62f), (0.03f, 0.68f), (0f, 0.68f)), Steel, Vector3.Zero);
                }, at);
                break;
            case "musket-balls":
                // Lead balls spilling from a drawn leather pouch.
                Matter hide = new("8a5a34", "5a381e") { Edge = "bd8a5c", Grain = 6f, Bump = 0.7f };
                Add(Turned((0f, -0.36f), (0.3f, -0.36f), (0.42f, -0.28f), (0.44f, -0.12f), (0.36f, 0.08f), (0.2f, 0.22f), (0.17f, 0.27f), (0.27f, 0.42f), (0.24f, 0.42f), (0.12f, 0.27f), (0f, 0.27f)), hide, new(-0.16f, 0, 0.18f));
                Ring(0.185f, 0.024f, new("d9c08c", "a88f5c") { Grain = 9f, Bump = 0.6f }, new(-0.16f, 0.25f, 0.18f)); Ring(0.18f, 0.02f, new("d9c08c", "a88f5c") { Grain = 9f, Bump = 0.6f }, new(-0.16f, 0.21f, 0.18f), new(5, 0, 3));
                foreach (var (x, y, z) in new[] { (0.36f, -0.24f, -0.02f), (0.12f, -0.24f, -0.34f), (0.38f, -0.24f, -0.3f), (-0.16f, -0.24f, -0.44f), (0.62f, -0.24f, -0.16f), (0.27f, -0.05f, -0.2f), (0.14f, -0.24f, -0.62f) }) Add(Ball(0.125f, 0.25f, 28), lead, new(x, y, z));
                break;
            case "crossbow-bolts":
                Group(new(0, -24, -46), () =>
                {
                    for (int i = 0; i < 4; i++) { int k = i; Bolted(0, 0, 0.5f, 0.05f, 0.21f, 0.24f, Paint("b5332a", "7c1f1a"), true, new(-0.405f + 0.27f * k, 0.05f * (k % 2), 0)); }
                    foreach (float z in new[] { -0.068f, 0.068f }) Add(Block(1.04f, 0.2f, 0.024f, 0.008f), new("7a4a2a", "4e2e18") { Grain = 7f, Bump = 0.3f }, new(0, 0, z));
                    foreach (float x in new[] { -0.52f, 0.52f }) Add(Rod(0.08f, 0.2f, 20), new("7a4a2a", "4e2e18") { Grain = 7f, Bump = 0.3f }, new(x, 0, 0));
                });
                break;
            case "arrows":
                for (int i = 0; i < 6; i++) Bolted(i, 6, 0.85f, 0.022f, 0.11f, 0.26f, Paint(i % 2 == 0 ? "e8e2d0" : "4f8f8a", i % 2 == 0 ? "c0b89e" : "2f6466"), false);
                break;
            case "rifle-rounds":
                for (int i = 0; i < 5; i++) Group(Vector3.Zero, () => Shot(0.105f, 0.76f, 0.062f, 0.36f, Copper), new(-0.46f + 0.23f * i, -0.6f, 0));
                foreach (float z in new[] { -0.12f, 0.12f }) Add(Block(1.18f, 0.11f, 0.03f, 0.008f), Steel, new(0, -0.555f, z)); Add(Block(1.18f, 0.03f, 0.26f, 0.008f), Steel, new(0, -0.615f, 0));
                break;
            case "buck-shells" or "slug-shells":
                bool slug = id == "slug-shells";
                Matter hull = slug ? Paint("2c6fb0", "1b4a7c") : Paint("c23428", "861f17");
                void Shell()
                {
                    Add(Turned((0f, 0f), (0.2f, 0f), (0.21f, 0.015f), (0.21f, 0.045f), (0.185f, 0.06f), (0.185f, 0.27f), (0f, 0.27f)), brass, Vector3.Zero);
                    Add(Turned((0f, 0.26f), (0.178f, 0.26f), (0.178f, 0.8f), (0.165f, 0.82f), (slug ? 0.13f : 0.05f, slug ? 0.82f : 0.8f), (0f, slug ? 0.8f : 0.78f)), hull, Vector3.Zero);
                    for (int i = 0; i < 24; i++) Group(new(0, 15f * i, 0), () => Add(Block(0.008f, 0.44f, 0.018f, 0f), hull with { Base = new Color(hull.Base).Lightened(0.14f).ToHtml(false) }, new(0.179f, 0.53f, 0)));
                    if (slug) Add(Turned((0.125f, 0.79f), (0.125f, 0.88f), (0.1f, 0.95f), (0.05f, 0.99f), (0f, 1f)), lead, Vector3.Zero);
                    else for (int i = 0; i < 6; i++) Group(new(0, 60f * i, 0), () => Add(Block(0.14f, 0.012f, 0.012f, 0f), hull with { Base = hull.Dark }, new(0.09f, 0.812f, 0)));
                }
                foreach (var (x, z) in new[] { (-0.34f, 0.12f), (0.08f, 0.28f), (0.42f, 0f) }) Group(Vector3.Zero, Shell, new(x, -0.5f, z));
                Group(new(0, -24, 90), Shell, new(0.42f, -0.3f, -0.42f));
                break;
            case "launcher-grenades":
                foreach (var (x, z) in new[] { (-0.3f, 0.2f), (0.3f, 0.26f), (0.02f, -0.24f) }) Group(Vector3.Zero, () =>
                {
                    Add(Turned((0f, -0.5f), (0.23f, -0.5f), (0.245f, -0.485f), (0.245f, -0.44f), (0.225f, -0.42f), (0.225f, -0.1f), (0f, -0.1f)), Metal("9aa4a0", "6b7571", "eef4f1"), Vector3.Zero);
                    Add(Turned((0.23f, -0.1f), (0.25f, -0.08f), (0.25f, 0.08f), (0.23f, 0.1f), (0f, 0.1f)), Paint("56633f", "3a452a"), Vector3.Zero);
                    Add(Turned((0.225f, 0.1f), (0.22f, 0.2f), (0.19f, 0.32f), (0.13f, 0.42f), (0.06f, 0.475f), (0f, 0.49f)), gold, Vector3.Zero);
                    Ring(0.226f, 0.012f, Dark, new(0, 0.11f, 0));
                }, new(x, 0, z));
                break;
            case "rail-slugs":
                foreach (var (at, open) in new[] { (new Vector3(0.06f, 0.24f, 0.08f), false), (new Vector3(-0.06f, -0.24f, -0.08f), true) }) Group(new(0, -24, -52), () =>
                {
                    Add(Turned((0f, -0.72f), (0.075f, -0.72f), (0.075f, 0.5f), (0.05f, 0.7f), (0f, 0.92f)), Metal("a4adbc", "6b7482", "ffffff"), Vector3.Zero);
                    Round(4, 0f, _ => Add(Cut(new[] { (Vector3.Right, 0.24f), (Vector3.Left, -0.05f), (new Vector3(1, 0.55f, 0), -0.2f), (Vector3.Down, 0.74f), (Vector3.Forward, 0.01f), (Vector3.Back, 0.01f) }, 0.003f, Vector3.One), Dark, Vector3.Zero), 45f);
                    foreach (float k in open ? new[] { 1f } : new[] { -1f, 1f }) Add(Cut(new[] { (Vector3.Right * k, 0.22f), (Vector3.Left * k, -0.012f), (Vector3.Up, 0.34f), (Vector3.Down, 0.3f), (Vector3.Forward, 0.2f), (Vector3.Back, 0.2f), (new Vector3(k, 0.8f, 0), 0.31f), (new Vector3(k, 0, 1), 0.22f), (new Vector3(k, 0, -1), 0.22f) }, 0.012f, Vector3.One), Copper, Vector3.Zero);
                    if (open) foreach (float y in new[] { -0.2f, 0.2f }) Add(Rod(0.09f, 0.04f), Dark, new(0, y, 0));
                }, at);
                break;
            case "smart-rounds":
                foreach (var (x, z) in new[] { (-0.36f, 0.14f), (0f, 0f), (0.36f, -0.14f) }) Group(Vector3.Zero, () =>
                {
                    Shot(0.14f, 0.62f, 0.115f, 0.2f, Dark, Metal("6f7886", "474e5a", "d5deec"));
                    Add(Turned((0.139f, 0.3f), (0.146f, 0.31f), (0.146f, 0.39f), (0.139f, 0.4f)), pane, Vector3.Zero); Round(8, 0.147f, _ => Add(Block(0.006f, 0.045f, 0.03f, 0f), Lamp("6fd0ff"), new(0, 0.35f, 0)));
                    Add(Turned((0.108f, 0.69f), (0.108f, 0.82f), (0.1f, 0.88f), (0f, 0.88f)), Steel, Vector3.Zero);
                    Add(Ball(0.1f, 0.3f, 28), new("2a8fd8", "0f4f94") { Edge = "bfeaff", Lit = 0.45f, Bump = 0f, Rough = 0.2f, Metal = 0.4f }, new(0, 0.88f, 0));
                }, new(x, -0.5f, z));
                break;
            default: throw new KeyNotFoundException($"'{id}' has no look of its own: draw one in PartLooks.cs");
        }
        return root;

        // A shaft with its head and its flights, one of a fanned sheaf tied in the middle.
        void Bolted(int i, int n, float half, float r, float head, float flight, Matter vane, bool stout, Vector3? alone = null)
        {
            float t = i - (n - 1) / 2f;
            Group(alone != null ? Vector3.Zero : new(0, -24, -46f + 7f * t), () =>
            {
                Add(Rod(r, 2f * half, 14), stout ? new("6e5034", "46301c") { Grain = 3f, Streak = 0f, Bump = 0.4f } : new("c79a62", "94693a") { Grain = 3f, Bump = 0.3f }, Vector3.Zero);
                Add(Cut(new[] { (new Vector3(1, 0.32f, 0), head * 0.42f), (new Vector3(-1, 0.32f, 0), head * 0.42f), (new Vector3(0, 0.12f, 1), head * 0.2f), (new Vector3(0, 0.12f, -1), head * 0.2f), (Vector3.Down, head * 0.6f), (Vector3.Up, head * 1.6f) }, 0.004f, Vector3.One), Bright, new(0, half + head * 0.5f, 0));
                Add(Rod(r * 1.4f, 0.07f, 14), Dark, new(0, half - 0.05f, 0));
                Round(3, 0f, _ => Add(Cut(new[] { (Vector3.Right, flight * 0.38f), (Vector3.Left, -r * 0.8f), (new Vector3(1, 0.7f, 0), flight * 0.34f), (new Vector3(1, -0.9f, 0), flight * 0.4f), (Vector3.Down, flight * 0.6f), (Vector3.Forward, 0.007f), (Vector3.Back, 0.007f) }, 0f, Vector3.One), vane, new(0, -half + flight * 0.75f, 0)), 30f);
                Add(Rod(r * 1.3f, 0.05f, 14), stout ? brass : vane, new(0, -half, 0));
            }, alone ?? new(0.055f * t, -0.055f * t * t * 0.2f, 0.07f * (i % 2)));
            if (i == n - 1) Group(new(0, -24, -46f), () => { foreach (float y in new[] { -0.03f, 0.03f }) Ring(0.13f, 0.024f, new("a57f48", "6c4d28") { Grain = 9f, Bump = 0.6f }, new(0, y, 0)); });
        }
    }
}
