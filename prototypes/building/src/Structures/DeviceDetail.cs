using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>Symbols a screen shows or a stencil carries: pictures, never text (design: no written words in the world).</summary>
public enum DeviceSymbol : byte { None, Gear, Bolt, Drop, Ring, Chevron, Grid, Crosshair, Gimbal, Bars, Crystal, Down, Warning, Arrows }

/// <summary>
/// The detail that makes a device read as a machine: armoured housings, glowing hearts, data
/// ports, vents, fins, gauges, valves, screens with symbols and hazard trim. None of it is drawn
/// per device by hand: each kind of device (its function) has one rule, and the rule reads the
/// type's own numbers (its mass, its parts) for how heavy and how busy it is, so every
/// constructor is built the same way and a heavier one comes out bigger and busier.
///
/// All of it is a few boxes, discs and bands per device, merged into the chunk mesh with the
/// rest, and looks only: never solid, never covering or sealing a face. Each piece names the face
/// it sits on, so it is hidden along with that face when a neighbour covers it.
/// Coordinates are cell units, -0.5 to 0.5; a device's front is -Z.
/// </summary>
public static class DeviceDetail
{
    // A small palette shared by every rule.
    const uint Gunmetal = 0x3b404a, Steel = 0x8d949c, HazardYellow = 0xf2b705, HazardBlack = 0x17181c,
        VentBody = 0x2a2e36, VentSlot = 0x07080a, Soot = 0x141417, ValveRed = 0xc1121f;

    static readonly Dir[] Sides = { Dir.PosX, Dir.NegX, Dir.PosZ, Dir.NegZ };

    public static List<Part> For(BlockType t)
    {
        var k = new Kit();
        switch (t.Function)
        {
            case "core": Core(k); break;
            case "constructor": Fabricator(k, t, DeviceSymbol.Gear); break;
            case "factory": Fabricator(k, t, DeviceSymbol.Grid); break;
            case "deconstructor": Fabricator(k, t, DeviceSymbol.Down); break;
            case "generator": Generator(k); break;
            case "container": Container(k); break;
            case "gyro": Gyro(k, t); break;
            case "thruster": Thruster(k, t); break;
            case "hover": Hover(k); break;
            case "chair": Chair(k, t); break;
            case "door": Door(k, t); break;
            case "light": Light(k); break;
            case "warp-drive":
            case "fold-drive": Drive(k, t); break;
            case "gear": Leg(k); break;
            case "weapon": Weapon(k, t); break;
            case "turret": Turret(k); break;
            case "forecast": break; // its mast and dish are its own parts
            case "scanner": break; // its mast, dish and coil are its own parts
            case "field-emitter": break; // its L and glowing strips are its own parts
            case "spotlight": break; // its housing, rim and lens are its own parts
            case "shield": break; // its drum and coil rings are its own parts
            case "solar": break; // its frame and cells are its own parts
            case "ladder": break;
            default: Fallback(k); break;
        }
        return k.Parts;
    }

    /// <summary>0 for the lightest device of its kind to 1 for the heaviest: a portable fabricator's 0.04 t is light, Fabricator T3's 1.7 t heavy.</summary>
    static float Heft(BlockType t, float light, float heavy) => Math.Clamp((t.Mass - light) / (heavy - light), 0f, 1f);

    // ---- Finishes -------------------------------------------------------------------------

    static PartFinish Armour(int metal = 2) => new() { Color = Gunmetal, Metal = metal, Texture = FaceTexture.Panel };
    static PartFinish Bare => new() { Color = Steel, Metal = 3, Texture = FaceTexture.Smooth };
    static PartFinish Hazard => new() { Color = HazardYellow, Accent = HazardBlack, Pattern = DetailPattern.FineHazard, Metal = 1 };
    static PartFinish Vent => new() { Color = VentBody, Accent = VentSlot, Pattern = DetailPattern.Grille, Metal = 1 };
    static PartFinish Screen(DeviceSymbol s) => new() { Symbol = s };
    static PartFinish Pulse(float speed) => new() { Anim = LightAnim.Pulse, Speed = speed };
    static PartFinish Blink(float speed) => new() { Anim = LightAnim.Strobe, Speed = speed };
    static PartFinish Grille => new() { Pattern = DetailPattern.Grille };
    static PartFinish Coat(uint c, int metal = 1) => new() { Color = c, Metal = metal, Texture = FaceTexture.Smooth };

    // ---- The display ----------------------------------------------------------------------

    /// <summary>A display at most, in metres: portrait, the constructor panel's shape.</summary>
    public static readonly Vector2 DisplayMost = new(0.52f, 0.74f);
    /// <summary>Metres: clear of the face's edges and of the bay; the bezel round it; how deep its pane sits behind the window; eye height over the face's foot.</summary>
    const float DisplayMargin = 0.06f, DisplayRim = 0.03f, PaneDepth = 0.006f, EyeHeight = 1.45f;

    /// <summary>
    /// Where a component's display sits on its front, across the face in the -0.5..0.5 box (<see cref="OnFace"/>'s u and v):
    /// at the face's right, right of its bay, as big as the constructor panel or as much of that as fits, its middle at eye
    /// height over the face's foot or as near as fits. One rule for every display: the symbol screens drawn here and the
    /// world screens a base's constructors carry in them. Null: it has no front.
    /// </summary>
    public static (float U0, float V0, float U1, float V1)? DisplayOn(BlockType t)
    {
        if (t.Front is not Dir d) return null;
        Vector3 right = OnFace(d, 1f, 0f, 0f), up = OnFace(d, 0f, 1f, 0f), size = t.Size.ToVector3();
        float w = MathF.Abs(Vector3.Dot(right, size)), h = MathF.Abs(Vector3.Dot(up, size)); // the face in metres
        float left = t.Parts.FirstOrDefault(p => p.Bay) is Part bay ? MathF.Max(Vector3.Dot(bay.Min, right), Vector3.Dot(bay.Max, right)) : -0.5f;
        float dw = MathF.Min(DisplayMost.X, (0.5f - left) * w - 2f * DisplayMargin), dh = dw * DisplayMost.Y / DisplayMost.X;
        if (dh > h - 2f * DisplayMargin) (dh, dw) = (h - 2f * DisplayMargin, (h - 2f * DisplayMargin) * DisplayMost.X / DisplayMost.Y);
        if (dw <= 0f) return null;
        float u1 = 0.5f - DisplayMargin / w, mid = Math.Clamp(EyeHeight, dh / 2f + DisplayMargin, h - dh / 2f - DisplayMargin) / h - 0.5f;
        return (u1 - dw / w, mid - dh / 2f / h, u1, mid + dh / 2f / h);
    }

    /// <summary>
    /// The display on the front: a bezel inlaid round it, its window cut in the face, and behind the window a shallow pocket
    /// whose back is the pane showing a symbol (a base constructor's world screen fills the window itself). All of it inside the box.
    /// </summary>
    static void Display(Kit k, BlockType t, DeviceSymbol symbol)
    {
        if (DisplayOn(t) is not var (u0, v0, u1, v1) || t.Front is not Dir d) return;
        Vector3 size = t.Size.ToVector3();
        float w = MathF.Abs(Vector3.Dot(OnFace(d, 1f, 0f, 0f), size)), h = MathF.Abs(Vector3.Dot(OnFace(d, 0f, 1f, 0f), size));
        float ru = DisplayRim / w, rv = DisplayRim / h, depth = PaneDepth / MathF.Abs(Vector3.Dot(d.Normal(), size));
        k.Inlay(d, u0 - ru, v0 - rv, u1 + ru, v1 + rv, PartStyle.Dark, Armour(1));
        k.Inlay(d, u0, v0, u1, v1, PartStyle.Dark, null).Window = true;
        var (walls, pane) = k.Pocket(d, u0, v0, u1, v1, depth);
        (walls.Style, walls.Finish) = (PartStyle.Dark, Coat(Soot, 0));
        (pane.Style, pane.Finish) = (PartStyle.Glow, Screen(symbol));
    }

    // ---- Shared pieces --------------------------------------------------------------------

    /// <summary>A port inlaid in a face: a dark socket with a lit pin that blinks.</summary>
    static void Port(Kit k, Dir d, float u, float v, float speed)
    {
        k.Inlay(d, u - 0.05f, v - 0.034f, u + 0.05f, v + 0.034f, PartStyle.Dark, Armour(1));
        k.Inlay(d, u - 0.026f, v - 0.01f, u + 0.026f, v + 0.01f, PartStyle.Glow, Blink(speed));
    }

    /// <summary>A hazard-striped band wrapped round the cell between two heights along an axis (sides only, ends open).</summary>
    static void Band(Kit k, int axis, float a0, float a1, float out_, PartFinish finish, PartStyle style = PartStyle.Accent)
    {
        float r = 0.5f + out_;
        Vector3 min = Geometry.Set(new Vector3(-r), axis, a0), max = Geometry.Set(new Vector3(r), axis, a1);
        k.Box(min, max, style, finish);
    }

    // ---- Rules ----------------------------------------------------------------------------

    /// <summary>
    /// A core, all of it inside its block (owner, 12 Dec: "no extraneous details outside the defined block"): armoured corner
    /// pillars inlaid down every edge, hazard caps on their tops, a glowing heart on every side that beats over the status ring,
    /// doubled data ports, hazard trim round the foot, an armour rim round the top and a crown of fins inlaid in it. It seals
    /// all round, so nothing is hollowed. No screen: its settings are on the Tab menu's CORE tab.
    /// </summary>
    static void Core(Kit k)
    {
        const float w = 0.15f, r = 0.2f, u0 = -0.5f + w, u1 = 0.5f - w;
        foreach (Dir d in Sides)
        {
            // Each edge's pillar is a strip in both faces that meet there.
            k.Inlay(d, -0.5f, -0.5f, u0, 0.5f, PartStyle.Dark, Armour());
            k.Inlay(d, u1, -0.5f, 0.5f, 0.5f, PartStyle.Dark, Armour());
            k.Inlay(d, u0, -0.47f, u1, -0.37f, PartStyle.Accent, Hazard);
            k.InlayDisc(d, 0f, 0f, r, PartStyle.Dark, Armour(), segments: 8);
            k.InlayDisc(d, 0f, 0f, r * 0.62f, PartStyle.Glow, Pulse(0.35f), segments: 8);
            k.Inlay(d, u0, 0.34f, u1, 0.45f, PartStyle.Dark, Armour(3));
            Port(k, d, -0.22f, -0.26f, 0.7f);
            Port(k, d, 0.22f, -0.26f, 0.45f);
        }
        foreach (float u in new[] { -0.5f, u1 })
            foreach (float v in new[] { -0.5f, u1 })
                k.Inlay(Dir.PosY, u, v, u + w, v + w, PartStyle.Accent, Hazard);
        k.Inlay(Dir.PosY, -0.27f, -0.27f, 0.27f, 0.27f, PartStyle.Dark, Armour(3));
        for (int i = 0; i < 5; i++)
        {
            float u = -0.24f + i * 0.12f;
            k.Inlay(Dir.PosY, u - 0.022f, -0.24f, u + 0.022f, 0.24f, PartStyle.Dark, Armour());
        }
    }

    /// <summary>
    /// A constructor, deconstructor or factory, all of it inlaid in its block: its work bay on its front (the data's bay) framed,
    /// a gantry rail across the bay's top with a carriage and lit print head for each nozzle, its display beside the bay, vents
    /// on its flanks, the hopper's hatch on top and hazard trim along the foot. Heavier machines get a bigger hatch, a second
    /// nozzle, a vent across the back and a stack's mouth. (Slice 2c gives it a hollowed bay behind glazing.)
    /// </summary>
    static void Fabricator(Kit k, BlockType t, DeviceSymbol symbol)
    {
        float heft = Heft(t, 0.04f, 1.72f);
        Dir front = Dir.NegZ;
        if (t.Parts.FirstOrDefault(p => p.Bay) is Part bay)
        {
            // On the front face, u runs along -X (the viewer's right) and v along +Y.
            float bu0 = -bay.Max.X, bu1 = -bay.Min.X, bv0 = bay.Min.Y, bv1 = bay.Max.Y;
            const float bar = 0.035f;
            k.Inlay(front, bu0 - bar, bv1, bu1 + bar, bv1 + bar, PartStyle.Dark, Armour());
            k.Inlay(front, bu0 - bar, bv0 - bar, bu1 + bar, bv0, PartStyle.Dark, Armour());
            k.Inlay(front, bu0 - bar, bv0, bu0, bv1, PartStyle.Dark, Armour());
            k.Inlay(front, bu1, bv0, bu1 + bar, bv1, PartStyle.Dark, Armour());
            float rail = bv1 - 0.06f;
            k.Inlay(front, bu0, rail - 0.025f, bu1, rail + 0.025f, PartStyle.Dark, Bare);
            int nozzles = heft > 0.45f ? 2 : 1;
            for (int i = 0; i < nozzles; i++)
            {
                float u = nozzles == 1 ? (bu0 + bu1) * 0.5f : bu0 + (bu1 - bu0) * (0.28f + 0.44f * i);
                k.Inlay(front, u - 0.045f, rail - 0.05f, u + 0.045f, rail + 0.04f, PartStyle.Accent, Coat(HazardYellow));
                k.Inlay(front, u - 0.012f, rail - 0.13f, u + 0.012f, rail - 0.05f, PartStyle.Glow, Pulse(2.5f));
            }
        }
        Display(k, t, symbol);
        foreach (Dir d in new[] { Dir.PosX, Dir.NegX })
            k.Inlay(d, -0.4f, -0.42f, 0.4f, -0.12f + 0.08f * heft, PartStyle.Dark, Vent);
        if (heft > 0.6f) k.Inlay(Dir.PosZ, -0.36f, -0.36f, 0.36f, 0.2f, PartStyle.Dark, Vent);
        // The hopper's hatch on top, towards the back: a rim round its dark mouth, hazard along its front edge.
        float h = 0.17f + 0.12f * heft, wall = 0.03f, cv = -0.1f;
        k.Inlay(Dir.PosY, -h, cv - h, h, cv + h, PartStyle.Dark, Armour(1));
        k.Inlay(Dir.PosY, -h + wall, cv - h + wall, h - wall, cv + h - wall, PartStyle.Dark, Coat(Soot, 0));
        k.Inlay(Dir.PosY, -h, cv + h - wall, h, cv + h, PartStyle.Accent, Hazard);
        if (heft > 0.5f)
        {
            k.InlayDisc(Dir.PosY, -0.36f, -0.32f, 0.06f, PartStyle.Dark, Armour(1), segments: 10);
            k.InlayDisc(Dir.PosY, -0.36f, -0.32f, 0.045f, PartStyle.Dark, Coat(Soot, 0), segments: 10);
        }
        k.Inlay(front, -0.5f, -0.5f, 0.5f, -0.43f, PartStyle.Accent, Hazard);
        foreach (float u in new[] { -0.45f, 0.45f })
            foreach (float v in new[] { -0.45f, 0.45f })
                k.Inlay(front, u - 0.022f, v - 0.022f, u + 0.022f, v + 0.022f, PartStyle.Dark, Bare);
    }

    /// <summary>
    /// A generator, all of it inlaid in its block: cooling fins down both flanks, a pulsing core light in a bezel on its front over
    /// a vent, hazard bands across the front, a vent across the back and its two exhaust mouths in the top.
    /// </summary>
    static void Generator(Kit k)
    {
        foreach (Dir d in new[] { Dir.PosX, Dir.NegX })
            foreach (float u in new[] { -0.3f, -0.21f, -0.12f, 0.12f, 0.21f, 0.3f })
                k.Inlay(d, u - 0.014f, -0.38f, u + 0.014f, 0.38f, PartStyle.Dark, Armour(2));
        Dir front = Dir.NegZ;
        k.InlayDisc(front, 0f, 0.06f, 0.2f, PartStyle.Dark, Armour());
        k.InlayDisc(front, 0f, 0.06f, 0.13f, PartStyle.Glow, Pulse(0.6f));
        k.Inlay(front, -0.24f, -0.3f, 0.24f, -0.18f, PartStyle.Dark, Vent);
        k.Inlay(front, -0.5f, 0.38f, 0.5f, 0.46f, PartStyle.Accent, Hazard);
        k.Inlay(front, -0.5f, -0.46f, 0.5f, -0.38f, PartStyle.Accent, Hazard);
        k.Inlay(Dir.PosZ, -0.36f, -0.36f, 0.36f, 0.3f, PartStyle.Dark, Vent);
        // On the top, u runs along +X and v along -Z: the mouths stand towards the back.
        foreach (float u in new[] { -0.24f, 0.24f })
        {
            k.InlayDisc(Dir.PosY, u, -0.26f, 0.075f, PartStyle.Dark, Armour(1), segments: 10);
            k.InlayDisc(Dir.PosY, u, -0.26f, 0.055f, PartStyle.Dark, Coat(Soot, 0), segments: 10);
        }
    }

    /// <summary>A container, all of it inlaid in its block: bands round its top and foot, two latches, a handle, and a stencilled grid.</summary>
    static void Container(Kit k)
    {
        foreach (Dir d in Sides)
        {
            k.Inlay(d, -0.4f, 0.37f, 0.4f, 0.44f, PartStyle.Dark, Bare);
            k.Inlay(d, -0.4f, -0.44f, 0.4f, -0.37f, PartStyle.Dark, Bare);
        }
        Dir front = Dir.NegZ;
        foreach (float u in new[] { -0.29f, 0.29f })
        {
            k.Inlay(front, u - 0.045f, -0.06f, u + 0.045f, 0.07f, PartStyle.Dark, Armour(2));
            k.Inlay(front, u - 0.025f, 0.07f, u + 0.025f, 0.12f, PartStyle.Dark, Bare);
        }
        k.Inlay(front, -0.15f, -0.27f, 0.15f, -0.2f, PartStyle.Dark, Armour(1));
        k.Inlay(front, -0.13f, -0.25f, 0.13f, -0.22f, PartStyle.Dark, Bare);
        k.Inlay(front, -0.13f, 0.1f, 0.13f, 0.33f, PartStyle.Body, new PartFinish { Symbol = DeviceSymbol.Grid, Texture = FaceTexture.Smooth });
    }

    /// <summary>A gyro: its ring housing shows, a band each side of the glowing rotor and a gimbal ring through it the other way, with its display on its front.</summary>
    static void Gyro(Kit k, BlockType t)
    {
        // On each flank the ring housing shows through a round port: a bright outer race, a dark gap,
        // the glowing rotor ring turning inside, and the hub.
        foreach (Dir d in Sides)
        {
            k.Disc(d, 0f, 0f, 0.42f, 0.025f, PartStyle.Dark, Bare, segments: 14);
            k.Disc(d, 0f, 0f, 0.35f, 0.012f, PartStyle.Dark, Coat(Soot, 0), lift: 0.025f, segments: 14);
            k.Disc(d, 0f, 0f, 0.29f, 0.004f, PartStyle.Glow, Pulse(1.2f), lift: 0.037f, segments: 14);
            k.Disc(d, 0f, 0f, 0.21f, 0.006f, PartStyle.Dark, Coat(Soot, 0), lift: 0.037f, segments: 12);
            k.Disc(d, 0f, 0f, 0.08f, 0.03f, PartStyle.Dark, Bare, lift: 0.037f, segments: 8);
        }
        Display(k, t, DeviceSymbol.Gimbal);
    }

    /// <summary>
    /// A thruster's nozzle: inside its nozzle blocks, from the flange at the body's end (the data's dark disc, at the block
    /// boundary) a round bell flaring to its mouth on the exhaust face (+Z), raised ribs along it (more round a wider bell: two
    /// for each block across, and two), soot inside the mouth and a lip that glows with heat, ending at the face. Nothing stands
    /// outside the block's box: the body's old proud band, vents and scoops are gone.
    /// </summary>
    static void Thruster(Kit k, BlockType t)
    {
        Part flange = t.Parts.FirstOrDefault(p => p.Style == PartStyle.Dark);
        // Along the exhaust a metre is 1 / length of the box: the lip and soot are metres deep on every tier, not stretched with it.
        float m = 1f / t.Size.Z, zf = flange?.Max.Z ?? 0.26f, lipZ = 0.5f - 0.06f * m, step = (lipZ - zf) / 3f;
        // Thrust per cell: T1 and T2 push 300-340 kN a cell, T3 about 520, T5 over 1,000.
        float hard = Math.Clamp((t.Thrust / t.Cells - 400f) / 500f, 0f, 1f);
        // Across, the box is the nozzle blocks' width on every tier: the lip's rim reaches their sides, the mouth inside it, and
        // the throat the same share of the mouth as T1's (a harder-pushing bell's fatter).
        const float rim = 0.495f, mouth = rim - 0.025f;
        float throat = mouth * (0.66f + 0.18f * MathF.Min(hard * 4f, 1f)), flare = (mouth - throat) / 3f;
        // Bare metal throughout: tinted bands read as paint stripes once the bell is metres across (T4, T5).
        // The bell and its mouth open on the nozzle's face (+Z): with that face against a block they are hidden with it.
        for (int i = 0; i < 3; i++)
            k.Tube(2, Vector3.Zero, throat + flare * i, throat + flare * (i + 1), zf + step * i, zf + step * (i + 1), PartStyle.Dark, Bare, segments: 16, caps: false).Mount = Dir.PosZ;
        // Soot across the mouth, its rim on the bell's.
        k.Tube(2, Vector3.Zero, mouth, mouth, lipZ - 0.01f * m, lipZ, PartStyle.Dark, Coat(Soot, 0), segments: 16).Mount = Dir.PosZ;
        // The lip, from the bell's mouth out to the rim at the face, glows with heat in the type's colour.
        k.Tube(2, Vector3.Zero, mouth, rim, lipZ, 0.5f, PartStyle.Glow, null, segments: 16, caps: false).Mount = Dir.PosZ;
        // Ribs along the bell, from the flange to the lip: each sunk a little into the bell (no face lying on it), standing to the rim's height off it.
        int ribs = 2 * (t.Size.X + 1);
        const float half = 0.012f, height = rim - mouth;
        for (int i = 0; i < ribs; i++)
        {
            float a = MathF.Tau * (i + 0.5f) / ribs, c = MathF.Cos(a), s = MathF.Sin(a);
            var points = new List<Vector3>();
            foreach (var (z, r) in new[] { (zf, throat), (lipZ, mouth) })
                foreach (float rad in new[] { r * 0.97f, r + height })
                    foreach (float w in new[] { -half, half })
                        points.Add(new Vector3(c * rad - s * w, s * rad + c * w, z));
            k.Hull(points, PartStyle.Dark, Bare).Mount = Dir.PosZ;
        }
    }

    /// <summary>A hover plate: its emitter is a slotted grille with a faint glow, four small emitter pods at the corners, and a hazard band.</summary>
    static void Hover(Kit k)
    {
        foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
            {
                var at = new Vector3(sx * 0.39f, 0f, sz * 0.39f);
                k.Tube(1, at, 0.075f, 0.075f, 0.02f, 0.1f, PartStyle.Dark, Armour(1), segments: 10);
                k.Tube(1, at, 0.05f, 0.05f, 0.005f, 0.02f, PartStyle.Glow, Grille, segments: 10);
            }
        k.Box(new Vector3(-0.514f, 0.1f, -0.514f), new Vector3(0.514f, 0.19f, 0.514f), PartStyle.Accent, Hazard);
        k.Tube(1, Vector3.Zero, 0.4f, 0.4f, -0.415f, -0.4f, PartStyle.Dark, Bare, segments: 16);
    }

    /// <summary>
    /// A chair or cockpit seat, read off the type's own parts so every piece stands on one: a
    /// headrest on the backrest's top, an armrest each side of the seat pan on a post from its side
    /// with a stick on it, a lamp each side on the console's top and a hazard ring round the
    /// pedestal's foot. Sizes are metres, so a stretched cockpit's pieces stay a person's size.
    /// </summary>
    static void Chair(Kit k, BlockType t)
    {
        Vector3 m = Vector3.One / t.Size.ToVector3(); // a metre in part units, along each axis
        const float e = 0.01f;
        bool Under(Part p, Vector3 at) => p.Min.X <= at.X + e && at.X <= p.Max.X + e && p.Min.Z <= at.Z + e && at.Z <= p.Max.Z + e;
        Part pan = t.Parts.FirstOrDefault(p => p.Style == PartStyle.Body && MathF.Abs(p.Max.Y - t.Seat.Y) < e && Under(p, t.Seat));
        if (pan == null) return;
        Part back = t.Parts.FirstOrDefault(p => p.Style == PartStyle.Body && MathF.Abs(p.Min.Y - pan.Max.Y) < e && MathF.Abs(p.Min.Z - pan.Max.Z) < e);
        if (back != null)
        {
            float w = MathF.Min(back.Max.X, 0.17f * m.X);
            k.Box(new Vector3(-w, back.Max.Y - 0.04f * m.Y, back.Min.Z - 0.03f * m.Z), new Vector3(w, back.Max.Y + 0.2f * m.Y, back.Max.Z), PartStyle.Dark, Armour(1));
        }
        foreach (int s in new[] { -1, 1 })
        {
            float x0 = s > 0 ? pan.Max.X : pan.Min.X, x1 = x0 + s * 0.07f * m.X, pad = pan.Max.Y + 0.17f * m.Y, mid = 0.5f * (x0 + x1);
            k.Box(new Vector3(x0, pan.Min.Y, pan.Max.Z - 0.08f * m.Z), new Vector3(x1, pad, pan.Max.Z), PartStyle.Dark, Armour(1));
            k.Box(new Vector3(x0, pad, pan.Min.Z), new Vector3(x1, pad + 0.05f * m.Y, pan.Max.Z), PartStyle.Dark, Armour(1));
            float z = pan.Min.Z + 0.12f * m.Z, top = pad + 0.05f * m.Y;
            k.Box(new Vector3(mid - 0.017f * m.X, top, z - 0.017f * m.Z), new Vector3(mid + 0.017f * m.X, top + 0.09f * m.Y, z + 0.017f * m.Z), PartStyle.Dark, Bare);
            k.Box(new Vector3(mid - 0.024f * m.X, top + 0.09f * m.Y, z - 0.024f * m.Z), new Vector3(mid + 0.024f * m.X, top + 0.115f * m.Y, z + 0.024f * m.Z), PartStyle.Accent, Coat(ValveRed));
        }
        if (Desk(t) is Part desk)
            foreach (int s in new[] { -1, 1 })
            {
                float x = s > 0 ? desk.Max.X - 0.06f * m.X : desk.Min.X + 0.06f * m.X;
                k.Box(new Vector3(x - 0.03f * m.X, desk.Max.Y, desk.Max.Z - 0.1f * m.Z), new Vector3(x + 0.03f * m.X, desk.Max.Y + 0.015f * m.Y, desk.Max.Z - 0.04f * m.Z),
                    PartStyle.Glow, Blink(s > 0 ? 0.6f : 0.4f));
            }
        if (t.Parts.FirstOrDefault(p => p.Style == PartStyle.Dark && MathF.Abs(p.Max.Y - pan.Min.Y) < e && Under(p, t.Seat)) is Part foot)
            k.Box(foot.Min - new Vector3(0.06f * m.X, 0f, 0.06f * m.Z), new Vector3(foot.Max.X + 0.06f * m.X, foot.Min.Y + 0.04f * m.Y, foot.Max.Z + 0.06f * m.Z), PartStyle.Accent, Hazard);
    }

    /// <summary>A chair's console: the dark housing its lit symbol screen sits on, or null.</summary>
    public static Part Desk(BlockType t)
    {
        Part screen = t.Parts.FirstOrDefault(p => p.Style == PartStyle.Glow && p.Finish is { Symbol: not DeviceSymbol.None });
        if (screen == null) return null;
        const float e = 0.01f;
        return t.Parts.FirstOrDefault(p => p.Style == PartStyle.Dark && Vector3.Max(p.Min, screen.Min) is var lo
            && Vector3.Min(p.Max, screen.Max) is var hi && lo.X <= hi.X + e && lo.Y <= hi.Y + e && lo.Z <= hi.Z + e);
    }

    /// <summary>
    /// A door: chunky plain jambs in the frame (hazard stripes belong on a dangerous opening, never round a person's door), a status
    /// lamp inlaid in its jamb at head height on each face, and seams across the leaf, flush with its faces.
    /// </summary>
    static void Door(Kit k, BlockType t)
    {
        // The jamb on +X (the data's dark post reaching the box's side, through its depth); the -X one mirrors it.
        Part jamb = t.Parts.FirstOrDefault(p => p.Style == PartStyle.Dark && p.Min.X > 0f && p.Max.X >= 0.5f - 1e-4f && p.Min.Z <= -0.5f + 1e-4f && p.Max.Z >= 0.5f - 1e-4f);
        if (jamb == null) return;
        // The chunky stop: 5 cm against each jamb's inner face, standing 5 cm either side of the leaf.
        float stop = jamb.Min.X - 0.05f / t.Size.X;
        foreach (int s in new[] { -1, 1 })
            k.Box(new Vector3(s * jamb.Min.X, -0.5f, -0.15f), new Vector3(s * stop, 0.46f, 0.15f), PartStyle.Accent, Armour(1));
        // On +Z the jamb's face runs along u = x, on -Z along u = -x.
        float inset = (jamb.Max.X - jamb.Min.X) * 0.2f, u0 = jamb.Min.X + inset, u1 = jamb.Max.X - inset;
        k.Inlay(Dir.PosZ, u0, 0.4f, u1, 0.455f, PartStyle.Glow, Pulse(0.25f));
        k.Inlay(Dir.NegZ, -u1, 0.4f, -u0, 0.455f, PartStyle.Glow, Pulse(0.25f));
        k.ClosedOnly = true;
        Part leaf = t.Parts.FirstOrDefault(p => p.ClosedOnly && p.Style == PartStyle.Body);
        float z = leaf?.Max.Z ?? 0.1f, foot = leaf?.Min.Y ?? -0.5f;
        k.Box(new Vector3(-0.007f, foot, -z), new Vector3(0.007f, 0.46f, z), PartStyle.Dark, Armour(1));
        foreach (float y in new[] { -0.32f, 0.24f })
            k.Box(new Vector3(-stop, y - 0.01f, -z), new Vector3(stop, y + 0.01f, z), PartStyle.Dark, Armour(1));
        k.ClosedOnly = false;
    }

    /// <summary>A light: a bezel round the lamp, a guard of two bars across it, and screws in its plate.</summary>
    static void Light(Kit k)
    {
        const float z0 = 0.38f, z1 = 0.44f, e = 0.26f, b = 0.04f;
        k.Box(new Vector3(-e, e - b, z0), new Vector3(e, e, z1), PartStyle.Dark, Armour(1));
        k.Box(new Vector3(-e, -e, z0), new Vector3(e, -e + b, z1), PartStyle.Dark, Armour(1));
        k.Box(new Vector3(-e, -e + b, z0), new Vector3(-e + b, e - b, z1), PartStyle.Dark, Armour(1));
        k.Box(new Vector3(e - b, -e + b, z0), new Vector3(e, e - b, z1), PartStyle.Dark, Armour(1));
        foreach (float x in new[] { -0.075f, 0.075f })
            k.Box(new Vector3(x - 0.012f, -e + b, z0 + 0.004f), new Vector3(x + 0.012f, e - b, z0 + 0.02f), PartStyle.Dark, Bare);
    }

    /// <summary>A warp drive or fold drive: field coils round it, a framed emitter on its front left of its display; heavier drives carry more coils, lit between.</summary>
    static void Drive(Kit k, BlockType t)
    {
        float heft = Heft(t, 10f, 12f);
        int coils = 2 + (int)MathF.Round(heft * 2f);
        for (int i = 0; i < coils; i++)
        {
            float z = -0.3f + 0.6f * i / (coils - 1);
            Band(k, 2, z - 0.045f, z + 0.045f, 0.02f, Armour(3), PartStyle.Dark);
            if (heft > 0.4f && i + 1 < coils) Band(k, 2, z + 0.12f, z + 0.14f, 0.01f, Pulse(0.8f), PartStyle.Glow);
        }
        Dir front = Dir.NegZ;
        // The emitter's frame, kept left of the display.
        float right = (DisplayOn(t)?.U0 ?? 0.38f) - 0.04f, left = MathF.Max(-0.46f, right - 0.68f);
        k.Face(front, left, 0.3f, right, 0.34f, 0.03f, PartStyle.Dark, Bare);
        k.Face(front, left, -0.34f, right, -0.3f, 0.03f, PartStyle.Dark, Bare);
        k.Face(front, left, -0.3f, left + 0.04f, 0.3f, 0.03f, PartStyle.Dark, Bare);
        k.Face(front, right - 0.04f, -0.3f, right, 0.3f, 0.03f, PartStyle.Dark, Bare);
        Display(k, t, DeviceSymbol.Crystal);
        k.Face(front, -0.5f, -0.5f, 0.5f, -0.42f, 0.012f, PartStyle.Accent, Hazard);
    }

    /// <summary>A landing leg: a broad foot pad and a hazard band under its housing.</summary>
    static void Leg(Kit k)
    {
        k.Tube(1, Vector3.Zero, 0.47f, 0.47f, -0.5f, -0.44f, PartStyle.Dark, Bare, segments: 16);
        k.Box(new Vector3(-0.414f, 0.3f, -0.414f), new Vector3(0.414f, 0.38f, 0.414f), PartStyle.Accent, Hazard);
    }

    /// <summary>A gun: a gatling gets its barrel cluster and an ammo box, a rocket pod a hazard band and a vent.</summary>
    static void Weapon(Kit k, BlockType t)
    {
        Part barrel = t.Parts.FirstOrDefault(p => p.Style == PartStyle.Dark && p.Min.Z <= -0.45f);
        if (barrel != null && barrel.Max.X - barrel.Min.X < 0.5f)
        {
            for (int i = 0; i < 3; i++)
            {
                float a = MathF.Tau * i / 3f + 0.5f;
                var at = new Vector3(MathF.Cos(a) * 0.1f, MathF.Sin(a) * 0.1f, 0f);
                k.Tube(2, at, 0.032f, 0.032f, -0.56f, -0.1f, PartStyle.Dark, Bare, segments: 8);
            }
            k.Box(new Vector3(0.3f, -0.26f, 0.0f), new Vector3(0.44f, 0.04f, 0.36f), PartStyle.Dark, Armour(1));
            k.Box(new Vector3(0.3f, 0.04f, 0.0f), new Vector3(0.44f, 0.08f, 0.36f), PartStyle.Accent, Hazard);
        }
        else
        {
            k.Box(new Vector3(-0.434f, -0.374f, 0.1f), new Vector3(0.434f, 0.374f, 0.2f), PartStyle.Accent, Hazard);
            k.Box(new Vector3(-0.3f, 0.36f, 0.24f), new Vector3(0.3f, 0.372f, 0.46f), PartStyle.Dark, Vent);
        }
    }

    /// <summary>The placeholder turret: a hazard ring round its turntable.</summary>
    static void Turret(Kit k) =>
        k.Tube(1, Vector3.Zero, 0.435f, 0.435f, -0.3f, -0.26f, PartStyle.Accent, Hazard, segments: 16);

    /// <summary>Any other device: hazard trim along its front foot and a status lamp.</summary>
    static void Fallback(Kit k)
    {
        k.Face(Dir.NegZ, -0.5f, -0.5f, 0.5f, -0.42f, 0.012f, PartStyle.Accent, Hazard);
        k.Face(Dir.NegZ, 0.36f, 0.38f, 0.44f, 0.44f, 0.012f, PartStyle.Glow, Pulse(0.4f));
    }

    // ---- Building -------------------------------------------------------------------------

    /// <summary>
    /// A point on a face: across it (u to the viewer's right, v up the face; on a top or bottom
    /// face up is towards -Z) and <paramref name="n"/> out from the cell's centre along its normal.
    /// The same frame as the mesher's face UVs.
    /// </summary>
    public static Vector3 OnFace(Dir d, float u, float v, float n)
    {
        Vector3 normal = d.Normal();
        Vector3 up = d.Axis() == 1 ? -Vector3.UnitZ : Vector3.UnitY;
        Vector3 right = Vector3.Cross(up, normal);
        return normal * n + right * u + up * v;
    }

    /// <summary>Builds detail parts in cell units.</summary>
    sealed class Kit
    {
        public readonly List<Part> Parts = new();
        /// <summary>Parts added while set belong to a door's leaf.</summary>
        public bool ClosedOnly;

        Part Add(PartStyle style, PartFinish finish, List<Polygon> polygons, Vector3 min, Vector3 max, Dir? mount)
        {
            var p = new Part { Style = style, Finish = finish, Polygons = polygons, Min = min, Max = max, Mount = mount, ClosedOnly = ClosedOnly };
            Parts.Add(p);
            return p;
        }

        /// <summary>A piece shaped as the hull round some points.</summary>
        public Part Hull(List<Vector3> points, PartStyle style, PartFinish finish) =>
            Add(style, finish, Geometry.ConvexHull(points), points.Aggregate(Vector3.Min), points.Aggregate(Vector3.Max), null);

        public Part Box(Vector3 a, Vector3 b, PartStyle style, PartFinish finish, Dir? mount = null)
        {
            Vector3 min = Vector3.Min(a, b), max = Vector3.Max(a, b);
            return Add(style, finish, Geometry.ConvexHull(Geometry.BoxPoints(min, max).ToList()), min, max, mount);
        }

        /// <summary>A plate on a face, across u0..u1 and v0..v1, standing <paramref name="height"/> proud of the face (or of <paramref name="lift"/> above it). Its back, against the face, is left out.</summary>
        public Part Face(Dir d, float u0, float v0, float u1, float v1, float height, PartStyle style, PartFinish finish, float lift = 0f)
        {
            Vector3 a = OnFace(d, u0, v0, 0.5f + lift), b = OnFace(d, u1, v1, 0.5f + lift + height);
            Vector3 min = Vector3.Min(a, b), max = Vector3.Max(a, b);
            List<Polygon> polygons = Geometry.ConvexHull(Geometry.BoxPoints(min, max).ToList());
            polygons.RemoveAll(p => Vector3.Dot(p.Normal, d.Normal()) < -0.99f);
            return Add(style, finish, polygons, min, max, d);
        }

        /// <summary>
        /// Inlaid in a face, across u0..u1 and v0..v1: only its outer face, exactly on the block's face, which the mesher cuts
        /// into the face beneath (the smaller of two faces in one plane keeps its place). Nothing stands past the box.
        /// </summary>
        public Part Inlay(Dir d, float u0, float v0, float u1, float v1, PartStyle style, PartFinish finish) =>
            Outer(Face(d, u0, v0, u1, v1, 0.01f, style, finish, lift: -0.01f), d);

        /// <summary>A disc inlaid in a face, centred at (u, v): only its outer face, on the block's face.</summary>
        public Part InlayDisc(Dir d, float u, float v, float r, PartStyle style, PartFinish finish, int segments = 12) =>
            Outer(Disc(d, u, v, r, 0.01f, style, finish, lift: -0.01f, segments: segments), d);

        static Part Outer(Part p, Dir d)
        {
            p.Polygons.RemoveAll(q => Vector3.Dot(q.Normal, d.Normal()) < 0.99f);
            p.Min = p.Polygons.SelectMany(q => q.Points).Aggregate(Vector3.Min);
            p.Max = p.Polygons.SelectMany(q => q.Points).Aggregate(Vector3.Max);
            return p;
        }

        /// <summary>
        /// A shallow pocket behind a face's window, <paramref name="depth"/> deep (box units along the face's normal): its four
        /// walls facing in, and its back facing out (the display's pane). Both mount on the face.
        /// </summary>
        public (Part Walls, Part Back) Pocket(Dir d, float u0, float v0, float u1, float v1, float depth)
        {
            Vector3 a = OnFace(d, u0, v0, 0.5f - depth), b = OnFace(d, u1, v1, 0.5f);
            Vector3 min = Vector3.Min(a, b), max = Vector3.Max(a, b);
            // The box's faces turned to face in: its open face (on the block's face) left out, its inner face the back.
            var turned = Geometry.ConvexHull(Geometry.BoxPoints(min, max).ToList())
                .Where(p => Vector3.Dot(p.Normal, d.Normal()) < 0.99f)
                .Select(p => new Polygon { Points = Enumerable.Reverse(p.Points).ToArray(), Normal = -p.Normal }).ToList();
            var back = turned.Where(p => Vector3.Dot(p.Normal, d.Normal()) > 0.99f).ToList();
            turned.RemoveAll(back.Contains);
            Vector3[] pane = back.SelectMany(p => p.Points).ToArray();
            return (Add(PartStyle.Dark, null, turned, min, max, d), Add(PartStyle.Dark, null, back, pane.Aggregate(Vector3.Min), pane.Aggregate(Vector3.Max), d));
        }

        /// <summary>A disc on a face, centred at (u, v), standing proud of it.</summary>
        public Part Disc(Dir d, float u, float v, float r, float height, PartStyle style, PartFinish finish, float lift = 0f, int segments = 12)
        {
            Vector3 c = OnFace(d, u, v, 0f);
            int axis = d.Axis();
            float n0 = d.Sign() * (0.5f + lift), n1 = d.Sign() * (0.5f + lift + height);
            Part p = Tube(axis, c, r, r, MathF.Min(n0, n1), MathF.Max(n0, n1), style, finish, segments);
            p.Polygons.RemoveAll(q => Vector3.Dot(q.Normal, d.Normal()) < -0.99f);
            p.Mount = d;
            return p;
        }

        /// <summary>
        /// A cylinder or cone along an axis through <paramref name="centre"/>, from <paramref name="a0"/>
        /// (radius r0) to <paramref name="a1"/> (radius r1) along that axis; its sides are smooth-shaded.
        /// Without caps it is an open band (a nozzle bell).
        /// </summary>
        public Part Tube(int axis, Vector3 centre, float r0, float r1, float a0, float a1, PartStyle style, PartFinish finish, int segments = 12, bool caps = true)
        {
            int ua = (axis + 1) % 3, va = (axis + 2) % 3;
            var points = new List<Vector3>();
            for (int i = 0; i < segments; i++)
            {
                float t = MathF.Tau * i / segments;
                foreach (var (end, r) in new[] { (a0, r0), (a1, r1) })
                {
                    Vector3 p = Geometry.Set(centre, axis, end);
                    p = Geometry.Set(p, ua, Geometry.Get(centre, ua) + MathF.Cos(t) * r);
                    p = Geometry.Set(p, va, Geometry.Get(centre, va) + MathF.Sin(t) * r);
                    points.Add(p);
                }
            }
            List<Polygon> polygons = Geometry.ConvexHull(points);
            // A cap lies in an end's plane; every other face is the side (a flat flare's too, near facing along the axis), smooth
            // round it: the cone's own normal, tipped from the radial by its flare.
            bool Cap(Polygon p) => p.Points.All(q => MathF.Abs(Geometry.Get(q, axis) - a0) < 1e-5f) || p.Points.All(q => MathF.Abs(Geometry.Get(q, axis) - a1) < 1e-5f);
            Vector3 along = Geometry.Set(Vector3.Zero, axis, 1f) * (r1 - r0);
            foreach (Polygon p in polygons)
                if (!Cap(p)) p.Normals = p.Points.Select(q => Vector3.Normalize((Vector3.Normalize(Geometry.Set(q - centre, axis, 0f)) * (a1 - a0) - along) * MathF.Sign(a1 - a0))).ToArray();
            if (!caps) polygons.RemoveAll(Cap);
            float rMax = MathF.Max(r0, r1);
            Vector3 min = Geometry.Set(centre - new Vector3(rMax), axis, a0), max = Geometry.Set(centre + new Vector3(rMax), axis, a1);
            return Add(style, finish, polygons, min, max, null);
        }
    }
}
