using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NV3 = System.Numerics.Vector3;
using Surfaces = System.Collections.Generic.List<(Godot.Material Material, Godot.Collections.Array Arrays)>;

namespace Slice.Vehicles;

/// <summary>
/// The hover bike's three looks (owner, 22 Dec: "Keep all the command chairs and hovercraft as styles, with A of each the default."; the
/// approved drawings, F:\Galhack test\chair-bike-looks\hover-bike.png): A the work bike, a lift fan at each end and the engine bare between
/// them; B the racer, a long wedge over two side turbines; C the trail bike, a tube frame on four lift pads. All keep one seat, one pair of
/// grips and footrests, one box (<see cref="HoverBike.HullMin"/>) and one way of riding. What glows is its lift, which works as long as it
/// stands there, the racer's jets while it is driven, and its lamps while it is ridden (<see cref="Lamps"/>). One mesh through the rule against z-fighting
/// (<see cref="Slice.Game.Assembled"/>), -z ahead, metres.
/// </summary>
static class BikeModel
{
    /// <summary>The middle of the right hand's grip on the bars (the left its mirror), and where the rider's feet frame stands: every style's, the bike's frame.</summary>
    public static readonly Vector3 Grip = new(0.36f, 0.965f, -0.2f), Rider = new(0f, 0.07f, 0.35f);

    /// <summary>The styles, the default first: what the tile table picks and calls them.</summary>
    public static readonly (string Id, string Name)[] Styles = { ("a", "Work bike"), ("b", "Racer"), ("c", "Trail bike") };

    /// <summary>The node holding what only shows while it is driven, where a style has any.</summary>
    public const string Jets = "Jets";
    /// <summary>The node holding its lamps lit: their lenses, their light and the air their beams light up.</summary>
    public const string Lamps = "Lamps";

    /// <summary>How far a headlamp points down, as a slope: the middle of its light meets flat ground some 20 m ahead.</summary>
    const float Dip = 0.075f;
    /// <summary>How far a beam is seen in the air, m.</summary>
    const float BeamLength = 7f;

    /// <summary>A lens a light leaves by: its middle just off the glass, and its edge, in order round it (a tail lamp's has none: it only glows on what is near it).</summary>
    readonly record struct Lens(Vector3 At, Vector3[] Rim);

    /// <summary>What a style is made of: its body, what only shows while it is driven (none: it has no jets), its lit lenses, and where its lights leave them.</summary>
    sealed record Drawn(Surfaces Body, Surfaces Jets, Surfaces Lit, IReadOnlyList<Lens> Heads, IReadOnlyList<Lens> Tails);

    const uint DK = 0x26292f, MID = 0x585f68, LT = 0xa8aeb4, CREAM = 0xe2d8be, BLK = 0x16171a, ORANGE = 0xec961c, RED = 0xc41e24, GREEN = 0x3a7860,
        YELLOW = 0xf2ba22, CANVAS = 0x5c624a, LEATHER = 0x96805c, STRAP = 0x54402c, ROLL = 0x783c28, LENS = 0xf0ecdc, TAIL = 0x9c1a14, SPRING = 0xe6aa28, GLASS = 0x223442,
        BEAM = 0xfff1d6, STOP = 0xff2a18;

    /// <summary>
    /// Each style's surfaces, its own and its jets' (none: it has no jets), worked out once on a worker, as every bike of a style draws the same ones.
    /// Some take a tenth of a second, so they start while the world is loading (<see cref="WarmUp"/>).
    /// </summary>
    static readonly IReadOnlyDictionary<string, Lazy<Task<Drawn>>> Worked =
        Styles.ToDictionary(s => s.Id, s => new Lazy<Task<Drawn>>(() =>
        {
            Kit.Ready();
            return Task.Run(() => Work(s.Id, s.Name));
        }));

    /// <summary>Each style's meshes (null: it has no jets), handed to the graphics card once (<see cref="Finish"/>).</summary>
    static readonly IReadOnlyDictionary<string, Lazy<(Mesh Body, Mesh Jets, Mesh Lit, Mesh[] Beams)>> Meshes = Styles.ToDictionary(s => s.Id, s => new Lazy<(Mesh, Mesh, Mesh, Mesh[])>(() =>
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Drawn d = Worked[s.Id].Value.GetAwaiter().GetResult();
        double waited = clock.Elapsed.TotalMilliseconds;
        (Mesh, Mesh, Mesh, Mesh[]) made = (Slice.Game.Assembled.Made(d.Body), d.Jets.Count > 0 ? Slice.Game.Assembled.Made(d.Jets) : null, Slice.Game.Assembled.Made(d.Lit),
            d.Heads.Select(h => (Mesh)Slice.Vessels.StructureMesh.Shaft(h.Rim, Ahead, BeamLength)).ToArray());
        GD.Print($"hover bikes: {s.Name}'s mesh handed over in {clock.Elapsed.TotalMilliseconds - waited:F2} ms, after {waited:F2} ms waiting for its worker");
        return made;
    }));

    /// <summary>Starts every style's surfaces on workers, while the world is loading, so none is worked out as a bike is set down.</summary>
    public static void WarmUp() { foreach (var (id, _) in Styles) _ = Worked[id].Value; }

    /// <summary>Every style's meshes there, before the first picture of the world: handing the first over takes tens of milliseconds, and no bike is drawn without its look.</summary>
    public static void Finish() { foreach (var (id, _) in Styles) _ = Meshes[id].Value; }

    static Drawn Work(string style, string name)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var k = new Kit();
        switch (style)
        {
            case "a": Work(k); break;
            case "b": Racer(k); break;
            case "c": Trail(k); break;
            default: throw new ArgumentException($"no hover bike style '{style}'");
        }
        var made = new Drawn(Slice.Game.Assembled.Joined(k.Parts), Slice.Game.Assembled.Joined(k.Driven), Slice.Game.Assembled.Joined(k.Lit), k.Heads, k.Tails);
        GD.Print($"hover bikes: {name} worked out in {clock.Elapsed.TotalMilliseconds:F1} ms on a worker");
        return made;
    }

    /// <summary>The way a headlamp points.</summary>
    static readonly Vector3 Ahead = new Vector3(0f, -Dip, -1f).Normalized();

    /// <summary>A bike of a style, unlit: in the world it gets its lamps (<see cref="Fit"/>), in the hand and in its picture it has none to light.</summary>
    public static Node3D Build(string style = "a")
    {
        if (!Meshes.TryGetValue(style, out var made)) throw new ArgumentException($"no hover bike style '{style}'");
        var (body, jets, _, _) = made.Value;
        var root = new Node3D();
        root.AddChild(new MeshInstance3D { Mesh = body });
        if (jets != null) root.AddChild(new MeshInstance3D { Name = Jets, Mesh = jets, Visible = false });
        root.AddChild(new OmniLight3D { Position = new Vector3(0f, -0.25f, 0f), LightColor = new Color(0.3f, 0.9f, 1f), LightEnergy = 1.1f, OmniRange = 4.5f, ShadowEnabled = false });
        return root;
    }

    /// <summary>
    /// The lamps of a bike of a style as the rules say, out: each headlamp a light of its own from its own lens, the style's light shared
    /// among them, and the tail lamp's glow on what is near.
    /// </summary>
    public static Node3D Fit(Node3D bike, string style, Slice.Game.SliceRules.BikeLampRules lamps)
    {
        var (_, _, lit, beams) = Meshes[style].Value;
        Drawn d = Worked[style].Value.Result;
        var lights = new Node3D { Name = Lamps, Visible = false };
        lights.AddChild(new MeshInstance3D { Mesh = lit, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        for (int i = 0; i < d.Heads.Count; i++)
        {
            lights.AddChild(new SpotLight3D
            {
                LightColor = Of(BEAM), LightEnergy = lamps.Energy / d.Heads.Count, SpotRange = lamps.Range, SpotAngle = lamps.Angle, SpotAttenuation = lamps.Attenuation, SpotAngleAttenuation = 0.45f,
                ShadowEnabled = false, Transform = new Transform3D(Basis.LookingAt(Ahead, Vector3.Up), d.Heads[i].At),
            });
            lights.AddChild(new MeshInstance3D { Name = $"Beam{i}", Mesh = beams[i], MaterialOverride = Slice.Vessels.StructureMesh.ShaftLook, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        foreach (Lens t in d.Tails)
            lights.AddChild(new OmniLight3D { Position = t.At, LightColor = Of(STOP), LightEnergy = lamps.TailEnergy, OmniRange = lamps.TailRange, ShadowEnabled = false });
        bike.AddChild(lights);
        return lights;
    }

    static Vector3 V(float x, float y, float z) => new(x, y, z);
    static Color Of(uint col) => Color.Color8((byte)(col >> 16), (byte)(col >> 8), (byte)col);

    // ---- What all three share ----------------------------------------------------------------------

    /// <summary>The bars, their grips where the hands reach (<see cref="Grip"/>), on a post at <paramref name="z"/>, with a bare plate on the clamp.</summary>
    static void Bars(Kit k, float z, float y)
    {
        k.Pair(s =>
        {
            k.Tube(0.02f, DK, V(s * 0.05f, y, z), V(s * 0.2f, 0.96f, z + 0.08f), V(s * 0.27f, Grip.Y, Grip.Z));
            k.Cyl(V(s * 0.26f, Grip.Y, Grip.Z), V(s * 0.45f, Grip.Y, Grip.Z), 0.026f, BLK);
            k.Cyl(V(s * 0.45f, Grip.Y, Grip.Z), V(s * 0.465f, Grip.Y, Grip.Z), 0.028f, LT);
        });
        k.Cyl(V(0, y - 0.22f, z - 0.03f), V(0, y, z - 0.01f), 0.032f, LT);
        k.Box(-0.09f, 0.09f, y - 0.02f, y + 0.09f, z - 0.05f, z + 0.03f, DK);
        k.Box(-0.07f, 0.07f, y + 0.085f, y + 0.096f, z - 0.035f, z + 0.015f, MID, 0.002f);
    }

    static void Pegs(Kit k, float x, uint col = MID) => k.Pair(s => k.Box(s * x, s * 0.45f, 0.3f, 0.335f, -0.12f, 0.1f, col, 0.008f));

    // ---- A: the work bike --------------------------------------------------------------------------
    static void Work(Kit k)
    {
        foreach (var (z, r) in new[] { (-0.86f, 0.40f), (0.76f, 0.42f) })
        {
            k.Ring(V(0, -0.03f, z), r, r - 0.07f, 0.30f, ORANGE);
            k.Ring(V(0, 0.268f, z), r - 0.01f, r - 0.09f, 0.032f, DK);
            k.Ring(V(0, -0.048f, z), r - 0.02f, r - 0.10f, 0.02f, DK);
            k.Cyl(V(0, 0, z), V(0, 0.24f, z), 0.10f, MID);
            k.Cyl(V(0, 0.239f, z), V(0, 0.29f, z), 0.10f, LT, 0.05f);
            for (int i = 0; i < 6; i++)
            {
                float t = i * MathF.Tau / 6 + 0.3f;
                k.Hull(MID, from q in new[] { (R: 0.09f, W: 0.12f), (R: r - 0.065f, W: 0.05f) } from d in new[] { (T: -q.W, Y: 0.19f), (T: q.W, Y: 0.23f), (T: -q.W, Y: 0.17f), (T: q.W, Y: 0.21f) }
                    select V(MathF.Cos(t + d.T) * q.R, d.Y, z + MathF.Sin(t + d.T) * q.R));
            }
            k.Ring(V(0, 0.015f, z), r - 0.065f, r - 0.115f, 0.02f, Kit.Glow);
            for (int i = 0; i < 4; i++) // cleats on the drum
            {
                float t = i * MathF.Tau / 4 + 0.78f, c = MathF.Cos(t), s = MathF.Sin(t);
                k.Hull(DK, (from w in new[] { -0.05f, 0.05f } from y in new[] { 0.02f, 0.2f } select V(c * (r + 0.012f) + s * w, y, z + s * (r + 0.012f) - c * w))
                    .Concat(from w in new[] { -0.05f, 0.05f } from y in new[] { 0.02f, 0.2f } select V(c * (r - 0.03f) + s * w, y, z + s * (r - 0.03f) - c * w)));
            }
        }
        k.Pair(s =>
        {
            k.Tube(0.032f, DK, V(s * 0.17f, 0.20f, -0.52f), V(s * 0.24f, 0.14f, -0.3f), V(s * 0.24f, 0.14f, 0.2f), V(s * 0.17f, 0.20f, 0.42f));
            k.Tube(0.022f, DK, V(s * 0.13f, 0.42f, 0.52f), V(s * 0.2f, 0.26f, 0.3f), V(s * 0.225f, 0.16f, 0.2f));
        });
        // The engine: fins round its block, its two pipes going aft.
        k.Box(-0.16f, 0.16f, 0.08f, 0.42f, -0.34f, 0.14f, MID);
        for (int i = 0; i < 6; i++) k.Box(-0.215f, 0.215f, 0.12f + i * 0.045f, 0.138f + i * 0.045f, -0.30f, 0.10f, LT, 0.004f);
        k.Pair(s => { k.Cyl(V(s * 0.13f, 0.25f, 0.1f), V(s * 0.2f, 0.25f, 0.17f), 0.033f, DK); k.Cyl(V(s * 0.2f, 0.25f, 0.16f), V(s * 0.2f, 0.21f, 0.36f), 0.035f, DK, 0.045f); });
        var tank = new[] { V(0, 0.40f, -0.52f), V(0, 0.52f, -0.56f), V(0, 0.70f, -0.44f), V(0, 0.68f, -0.14f), V(0, 0.50f, 0.02f), V(0, 0.40f, 0.02f) };
        k.Swell(0.2f, 0.18f, ORANGE, tank);
        k.Cyl(V(0, 0.68f, -0.32f), V(0, 0.72f, -0.32f), 0.045f, LT);
        k.Side(-0.15f, 0.15f, BLK, (0f, 0.40f), (0f, 0.48f), (0.36f, 0.475f), (0.62f, 0.54f), (0.78f, 0.54f), (0.78f, 0.42f));
        foreach (float z in new[] { 0.14f, 0.3f }) k.Box(-0.152f, 0.152f, 0.44f, 0.482f, z, z + 0.012f, DK, 0.002f);
        // The headlamp's block, and a rack behind with a strapped roll.
        k.Box(-0.17f, 0.17f, 0.46f, 0.74f, -0.74f, -0.56f, DK, 0.03f);
        k.Pair(s => k.Box(s * 0.10f, s * 0.14f, 0.47f, 0.52f, -0.60f, -0.40f, LT, 0.004f));
        k.Pair(s => k.Hull(DK, from x in new[] { 0.06f, 0.1f } from q in new[] { (Y: 0.3f, Z: -0.62f), (Y: 0.3f, Z: -0.56f), (Y: 0.47f, Z: -0.7f), (Y: 0.47f, Z: -0.6f) } select V(s * x, q.Y, q.Z)));
        k.Cyl(V(0, 0.60f, -0.73f), V(0, 0.60f, -0.79f), 0.10f, LT);
        k.Cyl(V(0, 0.60f, -0.785f), V(0, 0.60f, -0.797f), 0.085f, LENS);
        k.Head(V(0, 0.60f, -0.797f), 0.085f);
        k.Pair(s => k.Tube(0.016f, LT, V(s * 0.13f, 0.47f, 0.60f), V(s * 0.17f, 0.585f, 0.84f), V(s * 0.17f, 0.585f, 1.10f)));
        k.Cyl(V(-0.18f, 0.585f, 1.10f), V(0.18f, 0.585f, 1.10f), 0.016f, LT);
        k.Box(-0.26f, 0.26f, 0.598f, 0.80f, 0.84f, 1.08f, CANVAS, 0.04f);
        foreach (float x in new[] { -0.14f, 0.14f }) k.Box(x - 0.02f, x + 0.02f, 0.594f, 0.805f, 0.834f, 1.086f, BLK, 0.041f);
        k.Box(-0.12f, 0.12f, 0.53f, 0.585f, 1.085f, 1.117f, DK, 0.004f);
        k.Tail(-0.10f, 0.10f, 0.538f, 0.572f, 1.115f, 1.125f, 0.002f);
        k.Hazard(V(-0.151f, 0.425f, 0.04f), V(0, 0, 0.30f), V(0, 0.045f, 0), V(-1, 0, 0));
        k.Hazard(V(0.151f, 0.425f, 0.34f), V(0, 0, -0.30f), V(0, 0.045f, 0), V(1, 0, 0));
        Bars(k, -0.42f, 0.72f);
        Pegs(k, 0.235f);
    }

    // ---- B: the racer --------------------------------------------------------------------------------
    static void Racer(Kit k)
    {
        k.Swell(0.30f, 0.30f, RED, V(0, 0.16f, -1.28f), V(0, 0.21f, -1.28f), V(0, 0.56f, -0.62f), V(0, 0.62f, -0.05f), V(0, 0.44f, 0.06f), V(0, 0.08f, 0.06f), V(0, 0.06f, -0.8f));
        k.Box(-0.17f, 0.17f, 0.08f, 0.42f, 0f, 0.95f, DK);
        k.Side(-0.14f, 0.14f, BLK, (0f, 0.41f), (0f, 0.48f), (0.44f, 0.48f), (0.60f, 0.60f), (0.74f, 0.60f), (0.74f, 0.41f));
        k.Side(-0.19f, 0.19f, RED, (0.56f, 0.415f), (0.60f, 0.66f), (0.80f, 0.70f), (1.18f, 0.50f), (1.18f, 0.40f));
        k.Side(-0.018f, 0.018f, CREAM, (0.74f, 0.62f), (1.08f, 0.99f), (1.18f, 0.99f), (1.18f, 0.48f)); // the fin
        k.Side(-0.05f, 0.05f, CREAM, (-1.285f, 0.16f), (-1.285f, 0.225f), (-0.62f, 0.572f), (-0.40f, 0.60f), (-0.40f, 0.5f), (-0.62f, 0.45f));
        k.Pair(s =>
        {
            float a = s * 0.50f;
            k.Cyl(V(a, 0.17f, -0.62f), V(a, 0.17f, 0.80f), 0.17f, CREAM);
            k.Ring(V(a, 0.17f, -0.70f), 0.185f, 0.13f, 0.10f, DK, Vector3.Back);
            k.Cyl(V(a, 0.17f, -0.60f), V(a, 0.17f, -0.73f), 0.07f, LT, 0.012f);
            for (int i = 0; i < 8; i++)
            {
                float t = i * MathF.Tau / 8;
                k.Hull(MID, from r in new[] { 0.05f, 0.135f } from d in new[] { (T: -0.14f, W: 0f), (T: 0.14f, W: 0.03f) } from e in new[] { 0f, 0.004f }
                    select V(a + MathF.Cos(t + d.T) * r, 0.17f + MathF.Sin(t + d.T) * r, -0.635f - d.W - e));
            }
            k.Cyl(V(a, 0.17f, 0.80f), V(a, 0.17f, 1.05f), 0.165f, DK, 0.11f);
            k.Cyl(V(a, 0.17f, 1.045f), V(a, 0.17f, 1.053f), 0.09f, BLK);
            k.Drive(V(a, 0.17f, 1.05f), V(a, 0.17f, 1.06f), 0.085f);
            k.Ring(V(a, 0.17f, 0.10f), 0.174f, 0.16f, 0.10f, RED, Vector3.Back);
            k.Ring(V(a, 0.17f, 0.24f), 0.174f, 0.16f, 0.03f, RED, Vector3.Back);
            foreach (var (z0, z1) in new[] { (-0.28f, 0f), (0.42f, 0.66f) })
                k.Hull(DK, from p in new[] { (X: 0.16f, Y: 0.12f), (X: 0.16f, Y: 0.22f), (X: 0.36f, Y: 0.13f), (X: 0.36f, Y: 0.21f) } from z in new[] { z0, z1 } select V(s * p.X, p.Y, z));
            foreach (float z in new[] { -0.35f, 0.45f })
            {
                k.Box(a - 0.11f, a + 0.11f, -0.042f, 0.03f, z - 0.17f, z + 0.17f, DK);
                k.Box(a - 0.08f, a + 0.08f, -0.048f, -0.038f, z - 0.14f, z + 0.14f, Kit.Glow, 0.001f);
            }
            k.Hull(LENS, V(s * 0.10f, 0.40f, -0.92f), V(s * 0.17f, 0.36f, -0.92f), V(s * 0.12f, 0.525f, -0.68f), V(s * 0.21f, 0.48f, -0.68f), V(s * 0.10f, 0.36f, -0.90f), V(s * 0.17f, 0.40f, -0.70f));
            k.Head(V(s * 0.10f, 0.40f, -0.92f), V(s * 0.17f, 0.36f, -0.92f), V(s * 0.21f, 0.48f, -0.68f), V(s * 0.12f, 0.525f, -0.68f));
        });
        // The windscreen, one bent sheet of dark glass.
        k.Pair(s => k.Hull(GLASS, V(s * 0.10f, 0.58f, -0.52f), V(s * 0.23f, 0.52f, -0.50f), V(0, 0.58f, -0.56f), V(0, 0.90f, -0.34f), V(s * 0.17f, 0.84f, -0.31f), V(0, 0.58f, -0.53f), V(0, 0.90f, -0.32f), V(s * 0.22f, 0.52f, -0.47f)));
        k.Tail(-0.14f, 0.14f, 0.44f, 0.48f, 1.175f, 1.192f, 0.003f);
        Bars(k, -0.27f, 0.70f);
        Pegs(k, 0.165f, DK);
    }

    // ---- C: the trail bike ---------------------------------------------------------------------------
    static void Trail(Kit k)
    {
        k.Pair(s =>
        {
            foreach (var (z, zz) in new[] { (-0.84f, -0.46f), (0.84f, 0.42f) })
            {
                float x = s * 0.45f;
                k.Cyl(V(x, -0.03f, z), V(x, 0.10f, z), 0.235f, GREEN, 0.20f);
                k.Ring(V(x, -0.048f, z), 0.24f, 0.17f, 0.03f, BLK);
                k.Cyl(V(x, -0.043f, z), V(x, -0.028f, z), 0.172f, Kit.Glow);
                k.Cyl(V(x, 0.098f, z), V(x, 0.19f, z), 0.10f, DK, 0.07f);
                k.Cyl(V(x, 0.188f, z), V(x, 0.21f, z), 0.05f, LT);
                k.Tube(0.034f, CREAM, V(s * 0.14f, 0.30f, zz), V(s * 0.30f, 0.26f, (z + zz) / 2), V(x, 0.17f, z));
                Vector3 up = V(s * 0.13f, 0.44f, zz), low = V(s * 0.36f, 0.20f, z * 0.9f);
                k.Cyl(up, low, 0.018f, LT);
                k.Cyl(up.Lerp(low, 0.25f), up.Lerp(low, 0.7f), 0.034f, SPRING);
            }
            k.Tube(0.026f, CREAM, V(s * 0.14f, 0.62f, -0.44f), V(s * 0.16f, 0.24f, -0.40f), V(s * 0.16f, 0.18f, 0.36f), V(s * 0.13f, 0.42f, 0.56f), V(s * 0.12f, 0.50f, 0.98f));
            k.Tube(0.022f, CREAM, V(s * 0.14f, 0.62f, -0.44f), V(s * 0.12f, 0.42f, 0.10f), V(s * 0.13f, 0.42f, 0.56f));
            // Saddlebags on the rack's sides.
            k.Box(s * 0.155f, s * 0.38f, 0.36f, 0.62f, 0.56f, 1.02f, LEATHER, 0.03f);
            k.Box(s * 0.15f, s * 0.386f, 0.52f, 0.63f, 0.55f, 1.03f, STRAP, 0.02f);
            k.Box(s * 0.375f, s * 0.393f, 0.50f, 0.58f, 0.74f, 0.84f, LT, 0.003f);
        });
        k.Box(-0.13f, 0.13f, 0.18f, 0.43f, -0.30f, 0.32f, DK);
        for (int i = 0; i < 8; i++) k.Box(-0.15f, 0.15f, 0.20f, 0.36f, -0.26f + i * 0.075f, -0.23f + i * 0.075f, MID, 0.004f);
        k.Swell(0.13f, 0.12f, GREEN, V(0, 0.42f, -0.44f), V(0, 0.60f, -0.46f), V(0, 0.70f, -0.32f), V(0, 0.66f, -0.06f), V(0, 0.48f, 0.02f), V(0, 0.42f, 0.02f));
        k.Side(-0.145f, 0.145f, BLK, (0f, 0.42f), (0f, 0.48f), (0.44f, 0.48f), (0.60f, 0.53f), (0.74f, 0.53f), (0.74f, 0.44f));
        k.Box(-0.16f, 0.16f, 0.50f, 0.532f, 0.74f, 1.10f, LT, 0.006f);
        k.Cyl(V(-0.20f, 0.62f, 0.92f), V(0.20f, 0.62f, 0.92f), 0.09f, ROLL);
        foreach (float x in new[] { -0.13f, 0.10f }) k.Ring(V(x, 0.62f, 0.92f), 0.096f, 0.085f, 0.03f, BLK, Vector3.Right);
        // The board before the bars, two lamps on it, stays back to the frame, a crash hoop under.
        k.Hull(CREAM, from p in new[] { (X: -0.16f, Y: 0.52f), (X: 0.16f, Y: 0.52f), (X: -0.19f, Y: 0.78f), (X: 0.19f, Y: 0.78f) } from z in new[] { -0.56f, -0.53f } select V(p.X, p.Y, z + (p.Y - 0.52f) * 0.25f));
        k.Pair(s =>
        {
            k.Cyl(V(s * 0.085f, 0.60f, -0.53f), V(s * 0.085f, 0.60f, -0.62f), 0.062f, DK);
            k.Cyl(V(s * 0.085f, 0.60f, -0.615f), V(s * 0.085f, 0.60f, -0.627f), 0.05f, LENS);
            k.Head(V(s * 0.085f, 0.60f, -0.627f), 0.05f);
            foreach (float y in new[] { 0.56f, 0.61f }) k.Cyl(V(s * 0.13f, y, -0.44f), V(s * 0.13f, y, -0.53f), 0.014f, LT);
        });
        k.Hazard(V(0.15f, 0.69f, -0.5185f), V(-0.30f, 0, 0), V(0, 0.07f, 0.0175f), V(0, 0.2425f, -0.9701f));
        k.Tube(0.02f, LT, V(-0.15f, 0.30f, -0.42f), V(-0.22f, 0.34f, -0.72f), V(0.22f, 0.34f, -0.72f), V(0.15f, 0.30f, -0.42f));
        k.Tail(-0.08f, 0.08f, 0.497f, 0.535f, 1.095f, 1.12f, 0.003f);
        Bars(k, -0.38f, 0.72f);
        Pegs(k, 0.155f);
    }

    /// <summary>Solid pieces in metres, a material for each colour.</summary>
    sealed class Kit
    {
        /// <summary>The colour of lift at work, lit.</summary>
        public const uint Glow = 0x33e6ff;

        public readonly List<Slice.Game.Assembled.Part> Parts = new(), Driven = new(), Lit = new();
        public readonly List<Lens> Heads = new(), Tails = new();
        /// <summary>A material for each colour, and a ball 1 m in radius: made with the game, before any worker draws with them.</summary>
        static readonly Dictionary<uint, Material> Materials = new[] { DK, MID, LT, CREAM, BLK, ORANGE, RED, GREEN, YELLOW, CANVAS, LEATHER, STRAP, ROLL, LENS, TAIL, SPRING, GLASS, Glow, BEAM, STOP }.ToDictionary(c => c, Paint);
        static readonly Godot.Collections.Array[] Ball = { new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 10, Rings = 5 }.GetMeshArrays() };

        /// <summary>Makes them now, on the thread that asks.</summary>
        public static void Ready() => _ = Ball;

        static Material Of(uint col) => Materials[col];

        static Material Paint(uint col)
        {
            var c = Color.Color8((byte)(col >> 16), (byte)(col >> 8), (byte)col);
            return col is Glow or BEAM or STOP
                ? new StandardMaterial3D { AlbedoColor = c, EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = col == BEAM ? 4f : 2.2f }
                : col is LT or MID ? new StandardMaterial3D { AlbedoColor = c, Metallic = 0.7f, Roughness = 0.4f }
                : col is LENS or TAIL ? new StandardMaterial3D { AlbedoColor = c, Metallic = 0f, Roughness = 0.12f }
                : col is BLK or CANVAS or LEATHER or STRAP or ROLL ? new StandardMaterial3D { AlbedoColor = c, Metallic = 0f, Roughness = 0.85f }
                : new StandardMaterial3D { AlbedoColor = c, Metallic = 0.3f, Roughness = 0.45f };
        }

        public void Pair(Action<float> draw) { draw(1f); draw(-1f); }

        /// <summary>A solid from its corners: flat faces.</summary>
        public void Hull(uint col, IEnumerable<Vector3> points) => Hull(Parts, col, points);

        static void Hull(List<Slice.Game.Assembled.Part> to, uint col, IEnumerable<Vector3> points)
        {
            var b = new Faces();
            foreach (GalHack.Structures.Polygon p in GalHack.Structures.Geometry.ConvexHull(points.Select(v => new NV3(v.X, v.Y, v.Z)).ToList()))
            {
                Vector3[] q = p.Points.Select(v => new Vector3(v.X, v.Y, v.Z)).ToArray();
                var n = new Vector3(p.Normal.X, p.Normal.Y, p.Normal.Z);
                for (int i = 1; i + 1 < q.Length; i++) b.Tri(q[0], q[i], q[i + 1], n, n, n);
            }
            to.Add(new(b.Surfaces(), Of(col), Transform3D.Identity));
        }
        public void Hull(uint col, params Vector3[] points) => Hull(col, (IEnumerable<Vector3>)points);

        /// <summary>A box, its edges cut.</summary>
        public void Box(float x0, float x1, float y0, float y1, float z0, float z1, uint col, float cut = 0.012f)
        {
            if (x1 < x0) (x0, x1) = (x1, x0);
            float b = MathF.Min(cut, MathF.Min(x1 - x0, MathF.Min(y1 - y0, z1 - z0)) / 2.2f);
            Hull(col, from x in new[] { (At: x0, In: b), (At: x1, In: -b) } from y in new[] { (At: y0, In: b), (At: y1, In: -b) } from z in new[] { (At: z0, In: b), (At: z1, In: -b) } from e in new[] { 0, 1, 2 }
                select V(x.At + (e == 0 ? 0 : x.In), y.At + (e == 1 ? 0 : y.In), z.At + (e == 2 ? 0 : z.In)));
        }

        /// <summary>A side outline (z, y) carried from x0 to x1.</summary>
        public void Side(float x0, float x1, uint col, params (float Z, float Y)[] outline) => Hull(col, outline.SelectMany(p => new[] { V(x0, p.Y, p.Z), V(x1, p.Y, p.Z) }));

        /// <summary>An outline in the middle plane swelling to both sides, drawn in by <paramref name="inset"/> of itself at half width <paramref name="half"/>.</summary>
        public void Swell(float half, float inset, uint col, params Vector3[] outline)
        {
            Vector3 mid = outline.Aggregate(Vector3.Zero, (a, p) => a + p) / outline.Length;
            Hull(col, outline.Concat(outline.SelectMany(p => new[] { half, -half }.Select(x => (mid + (p - mid) * (1f - inset)) with { X = x }))));
        }

        static (Vector3 U, Vector3 V) Across(Vector3 w)
        {
            Vector3 u = w.Cross(MathF.Abs(w.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized();
            return (u, w.Cross(u));
        }

        static Faces Round(Vector3 a, Vector3 b, float r0, float r1, int n)
        {
            var f = new Faces();
            float length = a.DistanceTo(b);
            Vector3 w = (b - a) / length;
            var (u, v) = Across(w);
            for (int i = 0; i < n; i++)
            {
                Vector3 D(int k) => u * MathF.Cos(MathF.Tau * k / n) + v * MathF.Sin(MathF.Tau * k / n);
                Vector3 d0 = D(i), d1 = D(i + 1), n0 = (d0 + w * ((r0 - r1) / length)).Normalized(), n1 = (d1 + w * ((r0 - r1) / length)).Normalized();
                f.Tri(a + d0 * r0, a + d1 * r0, b + d1 * r1, n0, n1, n1);
                f.Tri(a + d0 * r0, b + d1 * r1, b + d0 * r1, n0, n1, n0);
                f.Tri(a, a + d0 * r0, a + d1 * r0, -w, -w, -w);
                f.Tri(b, b + d0 * r1, b + d1 * r1, w, w, w);
            }
            return f;
        }

        /// <summary>A round bar, or a cone, between two points, its side smooth.</summary>
        public void Cyl(Vector3 a, Vector3 b, float r, uint col, float? to = null, int n = 0) =>
            Parts.Add(new(Round(a, b, r, to ?? r, n > 0 ? n : r < 0.04f ? 10 : r < 0.12f ? 16 : 24).Surfaces(), Of(col), Transform3D.Identity));

        /// <summary>A lit disc that only shows while it is driven.</summary>
        public void Drive(Vector3 a, Vector3 b, float r) => Driven.Add(new(Round(a, b, r, r, 24).Surfaces(), Of(Glow), Transform3D.Identity));

        /// <summary>The edge a beam leaves its lens by, in order round it: round, square to the beam and of many sides, so neither an edge nor a side shows in the beam.</summary>
        static Vector3[] Mouth(Vector3 mid, float r)
        {
            Vector3 up = Vector3.Right.Cross(Ahead);
            return Enumerable.Range(0, 64).Select(i => mid + (Vector3.Right * MathF.Cos(MathF.Tau * i / 64) + up * MathF.Sin(MathF.Tau * i / 64)) * r).ToArray();
        }

        /// <summary>A round headlamp's glass lit, over the middle of its glass: 3 mm proud and just inside its edge.</summary>
        public void Head(Vector3 at, float r)
        {
            Lit.Add(new(Round(at + Vector3.Back * 0.004f, at + Vector3.Forward * 0.003f, r - 0.003f, r - 0.003f, 16).Surfaces(), Of(BEAM), Transform3D.Identity));
            Heads.Add(new(at + Vector3.Forward * 0.01f, Mouth(at + V(0f, 0f, -0.004f), r)));
        }

        /// <summary>A four-sided headlamp's glass lit, its corners in order round it.</summary>
        public void Head(params Vector3[] glass)
        {
            Vector3 mid = glass.Aggregate(Vector3.Zero, (a, p) => a + p) / glass.Length, off = (glass[2] - glass[0]).Cross(glass[3] - glass[1]).Normalized();
            if (off.Z > 0f) off = -off;
            Vector3[] lit = glass.Select(p => mid + (p - mid) * 0.95f).ToArray();
            Hull(Lit, BEAM, lit.Select(p => p + off * 0.004f).Concat(lit.Select(p => p - off * 0.004f)));
            Heads.Add(new(mid + off * 0.012f, Mouth(mid + off * 0.005f, MathF.Min((glass[1] + glass[2] - glass[0] - glass[3]).Length(), (glass[2] + glass[3] - glass[0] - glass[1]).Length()) / 4f)));
        }

        /// <summary>A tail lamp facing aft: its glass, and lit over it.</summary>
        public void Tail(float x0, float x1, float y0, float y1, float z0, float z1, float cut)
        {
            Box(x0, x1, y0, y1, z0, z1, TAIL, cut);
            const float In = 0.004f;
            Hull(Lit, STOP, from x in new[] { x0 + In, x1 - In } from y in new[] { y0 + In, y1 - In } from z in new[] { z1 - 0.004f, z1 + 0.003f } select V(x, y, z));
            Tails.Add(new(V((x0 + x1) / 2, (y0 + y1) / 2, z1 + 0.05f), Array.Empty<Vector3>()));
        }

        /// <summary>A bent tube, a ball at each corner.</summary>
        public void Tube(float r, uint col, params Vector3[] path)
        {
            for (int i = 0; i + 1 < path.Length; i++) Cyl(path[i], path[i + 1], r, col);
            foreach (Vector3 at in path.Skip(1).SkipLast(1))
                Parts.Add(new(Ball, Of(col), new Transform3D(Basis.FromScale(Vector3.One * r), at)));
        }

        /// <summary>A flat ring standing on a point: its outer and inner radius and its height along an axis (up).</summary>
        public void Ring(Vector3 at, float outer, float inner, float high, uint col, Vector3? axis = null)
        {
            const int n = 28;
            var f = new Faces();
            Vector3 w = axis ?? Vector3.Up, h = w * high;
            var (u, v) = Across(w);
            for (int i = 0; i < n; i++)
            {
                Vector3 D(int k) => u * MathF.Cos(MathF.Tau * k / n) + v * MathF.Sin(MathF.Tau * k / n);
                Vector3 a = D(i), b = D(i + 1), ao = at + a * outer, bo = at + b * outer, ai = at + a * inner, bi = at + b * inner;
                f.Tri(ao, bo, bo + h, a, b, b); f.Tri(ao, bo + h, ao + h, a, b, a);
                f.Tri(ai, bi, bi + h, -a, -b, -b); f.Tri(ai, bi + h, ai + h, -a, -b, -a);
                f.Tri(ao, bo, bi, -w, -w, -w); f.Tri(ao, bi, ai, -w, -w, -w);
                f.Tri(ao + h, bo + h, bi + h, w, w, w); f.Tri(ao + h, bi + h, ai + h, w, w, w);
            }
            Parts.Add(new(f.Surfaces(), Of(col), Transform3D.Identity));
        }

        /// <summary>Slanted hazard stripes on a flat rectangle: a corner, its way along and up, out of its face; 2 mm proud.</summary>
        public void Hazard(Vector3 at, Vector3 along, Vector3 up, Vector3 outward)
        {
            const float wide = 0.05f;
            float w = along.Length(), h = up.Length();
            Vector3 u = along / w, v = up / h;
            int k = 0;
            for (float t = -h; t < w; t += wide, k++)
            {
                var p = new List<Vector2> { new(0, 0), new(w, 0), new(w, h), new(0, h) };
                foreach (var (sign, least) in new[] { (1f, t), (-1f, -(t + wide)) })
                {
                    var kept = new List<Vector2>();
                    for (int i = 0; i < p.Count; i++)
                    {
                        Vector2 a = p[i], b = p[(i + 1) % p.Count];
                        float fa = sign * (a.X - a.Y) - least, fb = sign * (b.X - b.Y) - least;
                        if (fa >= 0f) kept.Add(a);
                        if (fa * fb < 0f) kept.Add(a.Lerp(b, fa / (fa - fb)));
                    }
                    p = kept;
                    if (p.Count < 3) break;
                }
                if (p.Count < 3 || p.Max(q => q.X) - p.Min(q => q.X) < 1e-3f) continue;
                Hull(k % 2 == 0 ? BLK : YELLOW, p.SelectMany(q => new[] { -0.002f, 0.002f }.Select(o => at + u * q.X + v * q.Y + outward * o)));
            }
        }

        /// <summary>Triangles, each wound to face the way its normals point.</summary>
        sealed class Faces
        {
            readonly List<Vector3> _at = new(), _n = new();

            public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc)
            {
                // (Godot's front faces wind clockwise.)
                if ((b - a).Cross(c - a).Dot(na + nb + nc) > 0f) (b, c, nb, nc) = (c, b, nc, nb);
                _at.Add(a); _at.Add(b); _at.Add(c);
                _n.Add(na); _n.Add(nb); _n.Add(nc);
            }

            public Godot.Collections.Array[] Surfaces()
            {
                var arrays = new Godot.Collections.Array();
                arrays.Resize((int)Godot.Mesh.ArrayType.Max);
                arrays[(int)Godot.Mesh.ArrayType.Vertex] = _at.ToArray();
                arrays[(int)Godot.Mesh.ArrayType.Normal] = _n.ToArray();
                arrays[(int)Godot.Mesh.ArrayType.Index] = Enumerable.Range(0, _at.Count).ToArray();
                return new[] { arrays };
            }
        }
    }
}
