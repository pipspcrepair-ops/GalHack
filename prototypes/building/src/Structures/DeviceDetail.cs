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
/// All of it is a few boxes, discs and recesses per device, merged into the chunk mesh with the
/// rest, and looks only: never solid, never covering or sealing a face. It keeps real relief
/// inside the cell (owner, 15 Dec: "Device faces keep their depth"): a face steps back in a recess
/// cut in the whole body, and pillars, discs, rims, ports and fins stand their height off its
/// floor, short of the face; only flat marks (stripes, caps, a ring of light) are inlaid. Each
/// piece names the face it sits on, so it is hidden along with that face when a neighbour covers
/// it. Coordinates are cell units, -0.5 to 0.5; a device's front is -Z.
/// </summary>
public static class DeviceDetail
{
    // A small palette shared by every rule.
    const uint Gunmetal = 0x3b404a, Steel = 0x8d949c, HazardYellow = 0xf2b705, HazardBlack = 0x17181c,
        VentBody = 0x2a2e36, VentSlot = 0x07080a, Soot = 0x141417;

    static readonly Dir[] Sides = { Dir.PosX, Dir.NegX, Dir.PosZ, Dir.NegZ };

    public static List<Part> For(BlockType t)
    {
        var k = new Kit();
        switch (t.Function)
        {
            case "core": Core(k); break;
            case "constructor": Fabricator(k, t, DeviceSymbol.Gear); break;
            case "factory": Fabricator(k, t, DeviceSymbol.Grid); FactoryMarks(k); break;
            case "thruster": Thruster(k, t); break;
            case "chair": Chair(k, t); break;
            case "forecast": break; // its mast and instruments are its own parts
            case "field-emitter": break; // its L and glowing strips are its own parts
            case "spotlight": break; // its housing, rim and lens are its own parts
            case "grav-lift": break; // an open frame: its struts and LEDs are its own parts, nothing on its open sides
            default: Fallback(k); break;
        }
        return Part.Merge(k.Parts);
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
    static PartFinish Coat(uint c, int metal = 1) => new() { Color = c, Metal = metal, Texture = FaceTexture.Smooth };

    // ---- The display ----------------------------------------------------------------------

    /// <summary>A display at most, in metres: portrait, the constructor panel's shape.</summary>
    public static readonly Vector2 DisplayMost = new(0.52f, 0.74f);
    /// <summary>Metres: clear of the face's edges and of the bay; the bezel round it; eye height over the face's foot.</summary>
    const float DisplayMargin = 0.06f, DisplayRim = 0.03f, EyeHeight = 1.45f;

    /// <summary>Metres: how deep a screen's pane sits behind its window, every screen's (a device's display, a cryopod's lamp and marks).</summary>
    public const float PaneDepth = 0.006f;

    /// <summary>
    /// Metres: how far proud of a screen's pane what is drawn on it in play stands (a locker's marks and
    /// lamp readout, a cryopod's marks): half the pane's depth, so its face is clear of the pane by more than the depth buffer ever tells apart
    /// (<see cref="GalHack.Geometry.Coplanar.Gap"/>) and still short of the face's plane, inside the window.
    /// </summary>
    public const float OnPane = PaneDepth / 2f;

    /// <summary>
    /// How far relief stops short of its face (box units): the deepest piece in a recess stands this far inside the cell, clear of the
    /// face's plane, so the face's window never cuts it and nothing of it lies in one plane with the face.
    /// </summary>
    const float StandOff = 0.006f;

    /// <summary>
    /// Where a look's display is on its front, across the face in the -0.5..0.5 box (<see cref="OnFace"/>'s u and v): the window of
    /// the pane it draws for one (<see cref="Part.Display"/>). Null: it draws none.
    /// </summary>
    public static (float U0, float V0, float U1, float V1)? DisplayOn(BlockType look)
    {
        if (look.Front is not Dir d || look.Detail.FirstOrDefault(p => p.Display) is not Part pane) return null;
        Vector3 right = OnFace(d, 1f, 0f, 0f), up = OnFace(d, 0f, 1f, 0f);
        float ua = Vector3.Dot(pane.Min, right), ub = Vector3.Dot(pane.Max, right), va = Vector3.Dot(pane.Min, up), vb = Vector3.Dot(pane.Max, up);
        return (MathF.Min(ua, ub), MathF.Min(va, vb), MathF.Max(ua, ub), MathF.Max(va, vb));
    }

    /// <summary>
    /// The place for a display on a front: at the face's right, right of its bay, as big as the constructor panel or as much of
    /// that as fits, its middle at eye height over the face's foot or as near as fits. Null: no room for one.
    /// </summary>
    static (float U0, float V0, float U1, float V1)? DisplayRoom(BlockType t, Dir d)
    {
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
    /// Draws a display on the front, where there is room for it: a bezel inlaid round it and, cut into the face, a shallow recess
    /// whose back is the pane showing a symbol, marked as the look's display (<see cref="DisplayOn"/>). All of it inside the box.
    /// </summary>
    static void Display(Kit k, BlockType t, DeviceSymbol symbol)
    {
        if (t.Front is not Dir d || DisplayRoom(t, d) is not var (u0, v0, u1, v1)) return;
        Vector3 size = t.Size.ToVector3();
        float w = MathF.Abs(Vector3.Dot(OnFace(d, 1f, 0f, 0f), size)), h = MathF.Abs(Vector3.Dot(OnFace(d, 0f, 1f, 0f), size));
        float ru = DisplayRim / w, rv = DisplayRim / h, depth = PaneDepth / MathF.Abs(Vector3.Dot(d.Normal(), size));
        k.Inlay(d, u0 - ru, v0 - rv, u1 + ru, v1 + rv, PartStyle.Dark, Armour(1));
        Part pane = k.Recess(d, u0, v0, u1, v1, depth, Coat(Soot, 0));
        (pane.Style, pane.Finish, pane.Display) = (PartStyle.Glow, Screen(symbol), true);
    }

    // ---- Shared pieces --------------------------------------------------------------------

    /// <summary>A port on the floor of a recess <paramref name="lift"/> below its face: a dark socket standing off it with a lit pin on it that blinks.</summary>
    static void Port(Kit k, Dir d, float u, float v, float speed, float lift, PartFinish socket)
    {
        k.Face(d, u - 0.05f, v - 0.034f, u + 0.05f, v + 0.034f, 0.018f, PartStyle.Dark, socket, lift);
        k.Face(d, u - 0.026f, v - 0.01f, u + 0.026f, v + 0.01f, 0.006f, PartStyle.Glow, Blink(speed), lift + 0.018f);
    }

    // ---- Rules ----------------------------------------------------------------------------

    /// <summary>
    /// A core, all of it inside its block (owner, 12 Dec: "no extraneous details outside the defined block") and in its old relief
    /// (owner, 15 Dec: "Yes, restore depth"): armoured corner pillars down every edge, the body stepping back between them on every
    /// side so a glowing heart beats over the status ring between two ribs, with hazard trim along the foot, an armour rim under
    /// the top and doubled data ports, every piece standing its old height off the recess floor; on top the pillars' hazard caps
    /// round a well where a crown of fins stands on an armour plate. The body stays whole behind its recesses, so it seals all
    /// round. No screen: its settings are on the Tab menu's CORE tab.
    /// </summary>
    static void Core(Kit k)
    {
        const float w = 0.15f, r = 0.2f, u0 = -0.5f + w, u1 = 0.5f - w, foot = -0.47f, head = 0.45f;
        // How far each side and the top step back: their deepest piece's height (the heart's disc and glow; the plate and fins).
        const float side = 0.03f + 0.014f + StandOff, top = 0.035f + 0.09f + StandOff;
        PartFinish armour = Armour(), heavy = Armour(3), socket = Armour(1), hazard = Hazard, ring = Pulse(0.35f);
        foreach (Dir d in Sides)
        {
            k.Recess(d, u0, foot, u1, head, side, armour);
            k.Inlay(d, u0, -0.11f, u1, 0.11f, PartStyle.Glow, null, -side); // the status ring, along the floor
            k.Face(d, u0, foot, u1, -0.37f, 0.012f, PartStyle.Accent, hazard, -side);
            k.Face(d, u0, 0.11f, u1, 0.145f, 0.012f, PartStyle.Dark, armour, -side);
            k.Face(d, u0, -0.145f, u1, -0.11f, 0.012f, PartStyle.Dark, armour, -side);
            k.Disc(d, 0f, 0f, r, 0.03f, PartStyle.Dark, armour, -side);
            k.Disc(d, 0f, 0f, r * 0.62f, 0.014f, PartStyle.Glow, ring, -side + 0.03f);
            k.Face(d, u0, 0.34f, u1, head, 0.02f, PartStyle.Dark, heavy, -side);
            Port(k, d, -0.22f, -0.26f, 0.7f, -side, socket);
            Port(k, d, 0.22f, -0.26f, 0.45f, -side, socket);
        }
        foreach (float u in new[] { -0.5f, u1 })
            foreach (float v in new[] { -0.5f, u1 })
                k.Inlay(Dir.PosY, u, v, u + w, v + w, PartStyle.Accent, hazard);
        k.Recess(Dir.PosY, u0, u0, u1, u1, top, armour);
        k.Face(Dir.PosY, -0.3f, -0.3f, 0.3f, 0.3f, 0.035f, PartStyle.Dark, heavy, -top);
        for (int i = 0; i < 5; i++)
        {
            float u = -0.24f + i * 0.12f;
            k.Face(Dir.PosY, u - 0.022f, -0.24f, u + 0.022f, 0.24f, 0.09f, PartStyle.Dark, armour, -top + 0.035f);
        }
    }

    /// <summary>
    /// A constructor, deconstructor or factory, all of it inside its block and in its old relief: its work bay on its front (the
    /// data's bay is its floor, set back from the face) framed by bars standing on that floor, a gantry rail across under the bay's
    /// lintel with a carriage, nozzle and lit print head for each, its display beside the bay, recessed vents on its flanks, the
    /// hopper's mouth sunk in its top with hazard along its front edge, hazard trim along the foot and bolts sunk at the front's
    /// corners where the face is whole. Heavier machines get a bigger, deeper hopper, a second nozzle, a vent across the back and a
    /// stack's mouth. (Slice 2c gives it a hollowed bay behind glazing.)
    /// </summary>
    static void Fabricator(Kit k, BlockType t, DeviceSymbol symbol)
    {
        float heft = Heft(t, 0.04f, 1.72f);
        Dir front = Dir.NegZ;
        PartFinish frame = Armour(), bare = Bare, soot = Coat(Soot, 0), housing = Armour(1);
        if (t.Parts.FirstOrDefault(p => p.Bay) is Part bay)
        {
            // On the front face, u runs along -X (the viewer's right) and v along +Y; the floor lies its depth in from the face.
            float bu0 = -bay.Max.X, bu1 = -bay.Min.X, bv0 = bay.Min.Y, bv1 = bay.Max.Y, floor = -(bay.Min.Z + 0.5f);
            const float bar = 0.035f;
            k.Recess(front, bu0 - bar, bv0 - bar, bu1 + bar, bv1 + bar, -floor, frame, back: false);
            k.Face(front, bu0 - bar, bv1, bu1 + bar, bv1 + bar, 0.03f, PartStyle.Dark, frame, floor);
            k.Face(front, bu0 - bar, bv0 - bar, bu1 + bar, bv0, 0.03f, PartStyle.Dark, frame, floor);
            k.Face(front, bu0 - bar, bv0, bu0, bv1, 0.03f, PartStyle.Dark, frame, floor);
            k.Face(front, bu1, bv0, bu1 + bar, bv1, 0.03f, PartStyle.Dark, frame, floor);
            float rail = bv1 - 0.06f;
            k.Face(front, bu0, rail - 0.025f, bu1, rail + 0.025f, 0.045f, PartStyle.Dark, bare, floor);
            int nozzles = heft > 0.45f ? 2 : 1;
            for (int i = 0; i < nozzles; i++)
            {
                float u = nozzles == 1 ? (bu0 + bu1) * 0.5f : bu0 + (bu1 - bu0) * (0.28f + 0.44f * i);
                k.Face(front, u - 0.045f, rail - 0.05f, u + 0.045f, rail + 0.035f, 0.07f, PartStyle.Accent, Coat(HazardYellow), floor);
                Vector3 tip = OnFace(front, u, rail - 0.05f, 0.5f + floor + 0.035f);
                k.Tube(1, tip, 0.012f, 0.026f, tip.Y - 0.1f, tip.Y, PartStyle.Dark, bare, segments: 8).Mount = front;
                k.Box(tip + new Vector3(-0.012f, -0.13f, -0.012f), tip + new Vector3(0.012f, -0.1f, 0.012f), PartStyle.Glow, Pulse(2.5f), front);
            }
        }
        Display(k, t, symbol);
        foreach (Dir d in new[] { Dir.PosX, Dir.NegX })
            k.Recess(d, -0.4f, -0.42f, 0.4f, -0.12f + 0.08f * heft, VentDepth, housing).Finish = Vent;
        if (heft > 0.6f) k.Recess(Dir.PosZ, -0.36f, -0.36f, 0.36f, 0.2f, VentDepth, housing).Finish = Vent;
        // The hopper's mouth on top, towards the back, sooty inside; hazard along its front edge.
        float h = 0.17f + 0.12f * heft, deep = 0.07f + 0.06f * heft, cv = -0.1f;
        k.Recess(Dir.PosY, -h, cv - h, h, cv + h, deep, frame).Finish = soot;
        k.Inlay(Dir.PosY, -h, cv + h, h, cv + h + 0.03f, PartStyle.Accent, Hazard);
        if (heft > 0.5f) k.Recess(Dir.PosY, -0.42f, -0.38f, -0.3f, -0.26f, 0.16f, housing).Finish = soot;
        k.Inlay(front, -0.5f, -0.5f, 0.5f, -0.43f, PartStyle.Accent, Hazard);
        foreach (float u in new[] { -0.45f, 0.45f })
            foreach (float v in new[] { -0.45f, 0.45f })
                if (k.Whole(front, u - 0.022f, v - 0.022f, u + 0.022f, v + 0.022f))
                    k.Recess(front, u - 0.022f, v - 0.022f, u + 0.022f, v + 0.022f, BoltDepth, bare);
    }

    /// <summary>Box units: how deep a vent's grille and a bolt's head sit in their face (as far as they stood off it before).</summary>
    const float VentDepth = 0.01f, BoltDepth = 0.018f;

    /// <summary>
    /// A thruster's nozzle: inside its nozzle blocks, from the flange at the body's end (the data's dark disc, at the block
    /// boundary) a round bell flaring to its mouth on the exhaust face (+Z), raised ribs along it (more round a wider bell: two
    /// for each block across, and two), soot inside the mouth and a lip that glows with heat, ending at the face. Nothing stands
    /// outside the block's box: the body's old proud band, vents and scoops are gone.
    /// </summary>
    static void Thruster(Kit k, BlockType t)
    {
        Part flange = t.Parts.FirstOrDefault(p => p.Style == PartStyle.Dark);
        float end = t.Parts.First(p => p.Style == PartStyle.Body).Max.Z; // where its body ends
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
        // Its warnings on the middle of each flank of its body, side by side, upright (toward its mount on the top and bottom): it goes in
        // a hull any way round, and whichever flank is stood beside says what it does. Bigger on a bigger body.
        string[] warnings = Looks.Warnings(t).ToArray();
        float size = Math.Clamp(0.2f * t.Size.X, 0.3f, 0.8f);
        foreach (Dir d in new[] { Dir.PosX, Dir.NegX, Dir.PosY, Dir.NegY })
            for (int i = 0; i < warnings.Length; i++)
                k.Sign(d, warnings[i], new Vector3(0f, 0f, (end - 0.5f) / 2f), (i - (warnings.Length - 1) / 2f) * size * 1.12f, size, t);
    }

    /// <summary>
    /// A chair or cockpit seat, read off the type's own parts so every piece stands on one: a
    /// headrest on the backrest's top, an armrest each side of the seat pan on a post from its side
    /// (bare on top: a seated body's forearm rests on it; owner, 13 Dec: no sticks in it), a lamp each side on the console's top and a hazard ring round the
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
            float x0 = s > 0 ? pan.Max.X : pan.Min.X, x1 = x0 + s * 0.07f * m.X, pad = pan.Max.Y + 0.17f * m.Y;
            k.Box(new Vector3(x0, pan.Min.Y, pan.Max.Z - 0.08f * m.Z), new Vector3(x1, pad, pan.Max.Z), PartStyle.Dark, Armour(1));
            k.Box(new Vector3(x0, pad, pan.Min.Z), new Vector3(x1, pad + 0.05f * m.Y, pan.Max.Z), PartStyle.Dark, Armour(1));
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
    /// The factory's top in its accent colour with 5 mm of it down each side, and a lit strip round it: flat marks inlaid, so its
    /// hopper's mouth and its screen's window open through all there is of them (a plate laid in a face kept its other sides across
    /// what was cut through it). The top's in two halves: the smaller of two faces in one plane keeps its place, and whole it would be
    /// the body's own size.
    /// </summary>
    static void FactoryMarks(Kit k)
    {
        foreach (float u in new[] { -0.5f, 0f }) k.Inlay(Dir.PosY, u, -0.5f, u + 0.5f, 0.5f, PartStyle.Accent, null);
        foreach (Dir d in Sides)
        {
            k.Inlay(d, -0.5f, 0.495f, 0.5f, 0.5f, PartStyle.Accent, null);
            k.Inlay(d, -0.5f, 0.36f, 0.5f, 0.42f, PartStyle.Glow, null);
        }
    }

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
        /// <summary>Each face's recesses so far (u0, v0, u1, v1).</summary>
        readonly List<(Dir D, float U0, float V0, float U1, float V1)> _cut = new();

        Part Add(PartStyle style, PartFinish finish, List<Polygon> polygons, Vector3 min, Vector3 max, Dir? mount)
        {
            var p = new Part { Style = style, Finish = finish, Polygons = polygons, Min = min, Max = max, Mount = mount };
            Parts.Add(p);
            return p;
        }

        /// <summary>A piece of polygons on a face, its bounds theirs.</summary>
        Part Add(PartStyle style, PartFinish finish, List<Polygon> polygons, Dir mount)
        {
            Vector3[] points = polygons.SelectMany(p => p.Points).ToArray();
            return Add(style, finish, polygons, points.Aggregate(Vector3.Min), points.Aggregate(Vector3.Max), mount);
        }

        /// <summary>The corners of u0..u1 by v0..v1 on a face, <paramref name="n"/> out from the cell's centre, in order round it.</summary>
        static Vector3[] Corners(Dir d, float u0, float v0, float u1, float v1, float n) =>
            new[] { OnFace(d, u0, v0, n), OnFace(d, u1, v0, n), OnFace(d, u1, v1, n), OnFace(d, u0, v1, n) };

        /// <summary>A piece shaped as the hull round some points.</summary>
        public Part Hull(List<Vector3> points, PartStyle style, PartFinish finish) =>
            Add(style, finish, Geometry.ConvexHull(points), points.Aggregate(Vector3.Min), points.Aggregate(Vector3.Max), null);

        public Part Box(Vector3 a, Vector3 b, PartStyle style, PartFinish finish, Dir? mount = null)
        {
            Vector3 min = Vector3.Min(a, b), max = Vector3.Max(a, b);
            return Add(style, finish, Geometry.ConvexHull(Geometry.BoxPoints(min, max).ToList()), min, max, mount);
        }

        /// <summary>
        /// A plate on a face, across u0..u1 and v0..v1, standing <paramref name="height"/> off the face, or off a recess's floor
        /// <paramref name="lift"/> (negative) below it: relief inside the cell stands on a floor and stops short of the face. Its
        /// back, against what it stands on, is left out.
        /// </summary>
        public Part Face(Dir d, float u0, float v0, float u1, float v1, float height, PartStyle style, PartFinish finish, float lift = 0f) =>
            Add(style, finish, Relief.Stand(Corners(d, u0, v0, u1, v1, 0.5f + lift), Corners(d, u0, v0, u1, v1, 0.5f + lift + height), d.Normal()), d);

        /// <summary>
        /// A flat mark (a stripe, a cap, a ring of light) inlaid in a face, or in a recess's floor <paramref name="lift"/> below it,
        /// across u0..u1 and v0..v1: only its outer face, exactly on what it marks, which the mesher cuts into the face beneath (the
        /// smaller of two faces in one plane keeps its place).
        /// </summary>
        public Part Inlay(Dir d, float u0, float v0, float u1, float v1, PartStyle style, PartFinish finish, float lift = 0f)
        {
            Part p = Face(d, u0, v0, u1, v1, 0.01f, style, finish, lift: lift - 0.01f);
            p.Polygons.RemoveAll(q => Vector3.Dot(q.Normal, d.Normal()) < 0.99f);
            p.Min = p.Polygons.SelectMany(q => q.Points).Aggregate(Vector3.Min);
            p.Max = p.Polygons.SelectMany(q => q.Points).Aggregate(Vector3.Max);
            return p;
        }

        /// <summary>
        /// A sign of the set painted on a face of the type's body: upright along the face's own up, <paramref name="size"/> m wide, its
        /// middle <paramref name="aside"/> m to the reader's right of where <paramref name="over"/> (box units) lies on the face.
        /// </summary>
        public Part Sign(Dir d, string name, Vector3 over, float aside, float size, BlockType t)
        {
            Vector3 up = OnFace(d, 0f, 1f, 0f), right = OnFace(d, 1f, 0f, 0f), box = t.Size.ToVector3();
            var sign = new Sign(name, (over + d.Normal() * 0.5f) * box + right * aside, up, d.Normal(), size);
            return Add(PartStyle.Body, new PartFinish { Texture = FaceTexture.Smooth, Sign = sign }, new List<Polygon> { Relief.Flat(sign.Outline(t.Size), d.Normal()) }, d);
        }

        /// <summary>
        /// Relief into a face (<see cref="Relief"/>, the one path): a recess across u0..u1 and v0..v1, <paramref name="depth"/> deep (box units along the
        /// face's normal). Its mouth is a window cut in the face; its walls face in and its back (unless the type's own part is its
        /// floor) faces out, in <paramref name="finish"/>; all of it mounts on the face. The block's body stays whole behind it, so a
        /// face with recesses in it still seals (a recess is a dead end: owner, 15 Dec, "sealing is about gaps, not flatness").
        /// Returns its back, or null.
        /// </summary>
        public Part Recess(Dir d, float u0, float v0, float u1, float v1, float depth, PartFinish finish, bool back = true)
        {
            _cut.Add((d, u0, v0, u1, v1));
            var (window, walls, floor) = Relief.Cut(Corners(d, u0, v0, u1, v1, 0.5f), Corners(d, u0, v0, u1, v1, 0.5f - depth), d.Normal());
            Add(PartStyle.Dark, null, new List<Polygon> { window }, d).Window = true;
            Add(PartStyle.Dark, finish, walls, d);
            return back ? Add(PartStyle.Dark, finish, new List<Polygon> { floor }, d) : null;
        }

        /// <summary>Is a face whole across u0..u1 and v0..v1: no recess cut into it there?</summary>
        public bool Whole(Dir d, float u0, float v0, float u1, float v1) =>
            !_cut.Any(c => c.D == d && c.U0 < u1 && u0 < c.U1 && c.V0 < v1 && v0 < c.V1);

        /// <summary>A disc on a face, centred at (u, v), standing proud of it (or of a recess's floor <paramref name="lift"/> below it).</summary>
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
