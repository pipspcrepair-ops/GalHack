using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

namespace GalHack.Structures;

/// <summary>
/// The device looks the owner approved (12 Dec, "Alright, lets go with that"; docs-staging weapons-sheet-src/device_set_full.py
/// and the helpers it takes from device_set_fable.py): each a builder drawing in metres inside its box, x the flank, y up, z the
/// front, as the sheet's scripts do, followed closely. <see cref="Make"/> turns a look into a type's parts: the sheet's front
/// (+z) onto the type's front, its up onto the type's up, the box stretched over the type's size (a look drawn at one tier fits
/// every tier) but for tier bars, which keep their 13 × 40 cm and count the type's tier. A body, and every piece in the open,
/// is a solid part (it collides and seals); what is drawn inside a hollow (the sheet's negative layers), on a face, or as fine
/// blades is detail. A hollow is a window cut in its face, walls facing in and a back; it is a dead end, so it seals.
/// </summary>
public static partial class Looks
{
    // The sheet's palette.
    const uint ST = 0x9aa3b1, DK = 0x4b525e, DP = 0x30353d, HW = 0x3b414b, HB = 0x262b32, LT = 0xb9c0cb, MID = 0x6b7380, HOUSE = 0x8b8f99,
        AMB = 0xf0a020, GRN = 0x3cbf6a, YEL = 0xf2d43a, BLU = 0x4f7dff, CYN = 0x33d0e0, ORN = 0xff6a2a, VIO = 0xb98cff, WHT = 0xe8eef5,
        RED = 0xd8343a, GLASS = 0x7fd0ff, LAMP = 0xfff3c2, BLADE = 0xe3e7ee, BORE = 0xa8adb7, BOREHOLE = 0x0c0d10;

    /// <summary>The glass set in a hollow's mouth (the sheet's pane).</summary>
    public const uint Glazing = 0x9fd8ff;

    /// <summary>Glass furred with frost and dust, nearly opaque (a dead cryopod's lid): one sheet, its finish ribbed, which the glass draws frosted.</summary>
    public const uint Frosted = 0xccd9e6;

    /// <summary>A clear lid of one sheet of glass, with no frame (a working cryopod's; a door's window): its finish plates, which the glass draws unframed.</summary>
    public const uint LidGlass = 0x8cd9ff;

    public delegate void Builder(Sheet s, float W, float H, float D);

    /// <summary>
    /// A look: its builder, the size it is drawn at (metres), whether it is drawn at the type's own size instead, and the sheet
    /// axes it keeps at one scale (centred) so what turns in their plane stays round and inside the box on every tier; and, set,
    /// how its moving pieces spin up and down, worked by hand; unset, as any device's do while it works (<see cref="Running"/>).
    /// </summary>
    sealed record Look(Builder Fn, Vector3 Drawn, bool OwnSize = false, string Even = "")
    {
        public Spool? Spool { get; init; }
    }

    /// <summary>A tool's bits and drums, in use only while worked (owner, 12 Dec): a second up to speed, a second and a half to coast still.</summary>
    static readonly Spool Worked = new(1f, 1.5f);

    /// <summary>A teleporter's lights run while it sends, and on the pad it arrives at: up in half a second, still again over one. (Before All: statics start in order.)</summary>
    static readonly Spool Sending = new(0.5f, 1f);

    /// <summary>Every other device's moving pieces, while it works (owner, 17 Dec): up in a second, easing still over a second and a half.</summary>
    static readonly Spool Running = new(1f, 1.5f, Worked: false);

    static Look At(Builder fn, float w, float h, float d) => new(fn, new Vector3(w, h, d));
    static Look Own(Builder fn) => new(fn, Vector3.One, true);

    static readonly Dictionary<string, Look> All = new()
    {
        ["chair-a"] = Own(ChairPilot), ["chair-b"] = Own(ChairCaptain), ["chair-c"] = Own(ChairSalvage),
        ["thruster-a"] = Own(ThrusterFinned), ["thruster-b"] = Own(ThrusterOpen), ["thruster-c"] = Own(ThrusterPlated),
        ["generator-a"] = At(GenA, 2, 2, 3), ["generator-b"] = At(GenB, 2, 2, 3), ["generator-c"] = At(GenC, 2, 2, 3), ["generator-d"] = Own(GenD),
        ["capacitor-a"] = At(CapA, 3, 3, 2), ["capacitor-b"] = At(CapB, 3, 3, 2), ["capacitor-c"] = At(CapC, 3, 3, 2), ["capacitor-d"] = Own(CapD),
        ["solar-b"] = Own(SolarB), ["solar-a"] = Own(SolarA), ["solar-c"] = Own(SolarC),
        ["gyro-a"] = At(GyroA, 2, 2, 2), ["gyro-b"] = Own(GyroB), ["gyro-d"] = Own(GyroD),
        ["hover-b"] = Own(HovB), ["hover-a"] = Own(HovA), ["hover-c"] = Own(HovC),
        ["gear"] = Own(Gear),
        ["door-a"] = At(DoorA, 2, 2, 1), ["door-b"] = At(DoorB, 2, 2, 1), ["door-c"] = At(DoorC, 2, 2, 1),
        ["life-support-a"] = At(LsA, 2, 3, 2), ["life-support-b"] = At(LsB, 2, 3, 2), ["life-support-c"] = At(LsC, 2, 3, 2),
        ["container-a"] = Own(CargoA), ["container-b"] = Own(CargoB), ["container-c"] = Own(CargoC), ["container-d"] = Own(CargoD),
        ["fabricator-press"] = Own(FabPress), ["fabricator-carousel"] = Own(FabCarousel), ["fabricator-cell"] = Own(FabCell), ["fabricator-portable"] = Own(FabPortable),
        ["decon-a"] = At(DecA, 2, 2, 2), ["decon-b"] = At(DecB, 2, 2, 2),
        ["warp-a"] = At(WarpA, 5, 2, 3), ["warp-b"] = At(WarpB, 3, 2, 5), ["warp-c"] = At(WarpC, 3, 2, 5),
        ["fold-a"] = At(FoldA, 3, 3, 3), ["fold-b"] = At(FoldB, 3, 3, 3), ["fold-c"] = At(FoldC, 3, 3, 3),
        ["shield-t1"] = Own(ShieldT1), ["shield-t2"] = Own(ShieldT2), ["shield-t3"] = Own(ShieldT3),
        ["scanner-t1"] = Own(ScannerT1), ["scanner-t2"] = Own(ScannerT2), ["scanner-t3"] = Own(ScannerT3),
        ["comms-t1"] = Own(CommsT1), ["comms-t2"] = Own(CommsT2), ["comms-t3"] = Own(CommsT3),
        ["drill-a"] = Own(DrillA) with { Spool = Worked },
        ["mining-laser"] = Own(Laser), ["mining-laser-b"] = Own(LaserSalvage),
        ["harvester-a"] = Own((s, W, H, D) => Harv(s, W, H, D, 1)) with { Spool = Worked }, ["harvester-b"] = Own((s, W, H, D) => Harv(s, W, H, D, 2)) with { Spool = Worked },
        ["harvester-c"] = Own((s, W, H, D) => Harv(s, W, H, D, 3)) with { Spool = Worked },
        ["gun-gatling"] = Own(GunGatling) with { Spool = Worked }, ["gun-cannon"] = Own(GunCannon), ["gun-rocket"] = Own(GunRocket), ["gun-laser"] = Own(GunLaser),
        ["gun-salvage"] = Own(GunSalvage), ["turret-minigun"] = Own(TurMinigun) with { Spool = Worked }, ["turret-flak"] = Own(TurFlak), ["turret-pd"] = Own(TurPd),
        ["turret-rocket"] = Own(TurRocket), ["turret-salvage"] = Own(TurSalvage), ["turret-plasma"] = Own(TurPlasma), ["turret-artillery"] = Own(TurArtillery),
        ["ladder"] = At(Ladder, 1, 1, 1),
        ["spotlight-drum"] = Own((s, _, _, _) => s.SpotDrum()), ["spotlight-yoke"] = Own((s, _, _, _) => s.SpotYoke()), ["spotlight-pod"] = Own((s, _, _, _) => s.SpotPod()), ["spotlight-flood"] = Own((s, _, _, _) => s.SpotFlood()),
        ["lamp-panel"] = Own((s, _, _, _) => s.LampPanel()), ["lamp-cage"] = Own((s, _, _, _) => s.LampCage()),
        ["teleporter-a"] = At(TpA, 2, 3, 2) with { Spool = Sending }, ["teleporter-b"] = At(TpB, 2, 3, 2) with { Spool = Sending },
        ["teleporter-c"] = At(TpC, 2, 3, 2) with { Spool = Sending },
        ["cryopod"] = At(Cryopod, 1, 3, 2),
        ["healing-arm"] = At(HealingArm, 1, 3, 1), ["healing-dispenser"] = At(HealingDispenser, 1, 3, 1), ["healing-frame"] = At(HealingFrame, 1, 3, 1),
    };

    public static bool Exists(string look) => All.ContainsKey(look) || Living.ContainsKey(look);

    /// <summary>A look's parts and detail for a type, and what each side it draws shows (<see cref="Sheet.Face"/>), its sheet front set on <paramref name="front"/>; a living fitting's in one of its forms (<see cref="Joins"/>).</summary>
    public static (List<Part> Parts, List<Part> Detail, Dictionary<Dir, string> Sides, LampBeam Beam) Make(string look, BlockType t, Dir front, int form = 0)
    {
        Look l = All.TryGetValue(look, out Look device) ? device : Living[look];
        var s = new Sheet(t, front, l.OwnSize ? (Vector3?)null : l.Drawn, l.Even) { Form = form };
        l.Fn(s, s.W, s.H, s.D);
        foreach (Part p in s.Parts.Concat(s.Detail))
            if (p.Motion is { Kind: MotionKind.Spin or MotionKind.Slide } m) p.Motion = m with { Spool = l.Spool ?? Running };
        var detail = Part.Merge(s.Detail);
        if (s.Parts.Count + detail.Count > 64) throw new InvalidOperationException($"{t.Id}: look '{look}' draws {s.Parts.Count + detail.Count} parts, past 64");
        return (s.Parts, detail, s.Shows, s.Beam);
    }

    // ---- the scripts' outlines ----------------------------------------------------------------------------------------

    static (float U, float V)[] R(float u0, float v0, float u1, float v1) => new[] { (u0, v0), (u1, v0), (u1, v1), (u0, v1) };

    static (float U, float V)[] Octagon(float u0, float v0, float u1, float v1, float c) =>
        new[] { (u0 + c, v0), (u1 - c, v0), (u1, v0 + c), (u1, v1 - c), (u1 - c, v1), (u0 + c, v1), (u0, v1 - c), (u0, v0 + c) };

    /// <summary>
    /// How far every edge of a look that fills its block is cut, metres: stacked, each device reads apart (owner, 15 Dec). It is only
    /// drawn: the block seals, collides and stops light as its whole box, and the mesher draws what shows in the groove (<see cref="Presentation.ChunkMesher"/>).
    /// </summary>
    public const float Crimp = 0.03f;

    static Sheet.Hollow Hole(string face, (float, float)[] outline, float depth, uint back = HB) => new(face, outline, depth, HW, back);

    // ==================================================================== POWER (amber)
    static void GenA(Sheet s, float W, float H, float D)
    {
        s.Body(Hole("+z", s.Disc("+z", 1, 1, 0.62f), 0.35f));
        s.Layer = -1;
        s.Moving = PartMotion.Spin(s.Point(1, 1, D), s.Axis(2), 1.6f); // the rotor turns on its hub, its vanes 5 cm clear of the hollow's back
        for (int i = 0; i < 8; i++)
        {
            float a = MathF.PI / 4 * i, z0 = D - 0.3f, z1 = D - 0.27f;
            var tri = new[] { (1f, 1f), (1 + 0.56f * MathF.Cos(a), 1 + 0.56f * MathF.Sin(a)), (1 + 0.56f * MathF.Cos(a + 0.45f), 1 + 0.56f * MathF.Sin(a + 0.45f)) };
            s.Hull(AMB, tri.SelectMany(q => new[] { new Vector3(q.Item1, q.Item2, z0), new Vector3(q.Item1, q.Item2, z1) }).ToArray());
        }
        s.Frustum(2, 1, 1, 0.15f, 0.15f, D - 0.35f, D - 0.04f, DK, 12, glowCap: AMB, keep: D - 0.35f); s.Layer = 0;
        s.Moving = null;
        s.Rect("+z", 0, 0, W, 0.12f, AMB); s.Tier(2, H); s.Warn(s.TrueW - 0.06f, s.TrueH - 0.2f, 0.29f);
        GeneratorSides(s, 'A');
    }

    static void GenB(Sheet s, float W, float H, float D)
    {
        s.Body(); s.Tier(2, H); s.Warn(s.TrueW - 0.1f, s.TrueH - 0.18f, 0.24f);
        // The panel, two dials and a row of switches, its display under it.
        var panel = s.Recess(Hole("+z", R(0.72f, 0.7f, 1.8f, 1.3f), 0.1f, DK));
        foreach (float u in new[] { 0.95f, 1.3f }) panel.Ring(u, 1, 0.09f, 0.14f, 0.07f, LT).Disc(u, 1, 0.04f, 0.05f, AMB);
        foreach (float v in new[] { 0.86f, 1f, 1.14f }) panel.Pad(1.55f, v - 0.04f, 1.7f, v + 0.04f, 0.06f, LT);
        s.Display(0.2f, 0.2f, 1.8f, 0.52f).Gauge(Reading.Output, 0.28f, 0.28f, 1.72f, 0.44f, AMB);
        GeneratorSides(s, 'B');
    }

    static void GenC(Sheet s, float W, float H, float D)
    {
        s.Body(Hole("+z", R(0.25f, 0.45f, 1.75f, 1.25f), 0.5f)); s.Tier(2, H); s.Rect("+z", 0, 0, W, 0.12f, AMB); s.Warn(s.TrueW - 0.15f, s.TrueH - 0.4f, 0.45f);
        s.Layer = -1;
        int k = 0;
        foreach (float cy in new[] { 0.68f, 1.02f }) // rods, wall to wall, pulsing in turn
            s.Frustum(0, cy, D - 0.26f, 0.13f, 0.13f, 0.25f, 1.75f, 0xffc04a, 12, glow: true, pulse: 0.8f + 0.3f * k++);
        s.Layer = 0;
        GeneratorSides(s, 'C');
    }

    /// <summary>A capacitor's cell: a display, its charge bar on it, <paramref name="rim"/> in from its edges, the <paramref name="i"/>th of <paramref name="n"/> that show the charge between them.</summary>
    static void Cell(Sheet s, float u0, float v0, float u1, float v1, float rim, bool up, int i = 0, int n = 1) =>
        s.Display(u0, v0, u1, v1).Gauge(Reading.Charge, u0 + rim, v0 + rim, u1 - rim, v1 - rim, AMB, up, i / (float)n, (i + 1) / (float)n);

    static void CapA(Sheet s, float W, float H, float D)
    {
        s.Body(); s.Tier(2, H);
        for (int i = 0; i < 5; i++) { float u = 0.18f + i * 0.55f; Cell(s, u, 0.2f, u + 0.42f, 2.3f, 0.1f, true, i, 5); }
        s.Warn(s.TrueW - 0.15f, s.TrueH - 0.35f, 0.45f);
        CapacitorSides(s, 'A');
    }

    static void CapB(Sheet s, float W, float H, float D)
    {
        s.Body(); s.Tier(2, H);
        for (int i = 0; i < 9; i++) // filled along each row, the lowest first
        {
            float u = 0.2f + i % 3 * 0.9f, v = 0.2f + i / 3 * 0.75f;
            Cell(s, u, v, u + 0.8f, v + 0.62f, 0.1f, false, i, 9);
        }
        s.Warn(s.TrueW - 0.2f, s.TrueH - 0.45f, 0.6f);
        CapacitorSides(s, 'B');
    }

    static void CapC(Sheet s, float W, float H, float D)
    {
        s.Body(); s.Tier(2, H);
        // Fins on the front, standing in a sunk panel, wall to wall across it.
        var fins = s.Recess(Hole("+z", R(0.15f, 0.2f, 2.3f, 2.19f), 0.08f, ST));
        for (int i = 0; i < 9; i++) fins.Stand(R(0.15f, 0.2f + i * 0.24f, 2.3f, 0.27f + i * 0.24f), DK);
        Cell(s, 2.5f, 0.2f, 2.85f, 2.35f, 0.08f, true);
        s.Warn(s.TrueW - 0.1f, s.TrueH - 0.2f, 0.3f);
        CapacitorSides(s, 'C');
    }

    // ==================================================================== CONTROL (red)
    /// <summary>
    /// A door: jambs, lintel and a 3 mm sill frame the leaf, set back <paramref name="depth"/> from each face, both faces alike,
    /// a lamp on the lintel. The leaf is two halves, its <paramref name="inlays"/> laid across both, that part where the look says: at
    /// the middle, each sliding into the jamb on its side, or at <paramref name="seam"/> metres up, the upper into the head and the
    /// lower into the sill, both there together (<see cref="PartMotion.Leaf"/>): the one thing drawn shut, moving and open. A
    /// <paramref name="window"/> is an opening right through the half it lies in, framed, with one clear sheet in it. The leaf closes
    /// the doorway only while the door is shut; the sill is a plate lying flat on the deck, which nothing walking through meets. The frame stays thin on every size (owner, 17 Dec:
    /// "thin the frames on the bigger doors too"): the head is a fiftieth of the door's height, right across, which on a 2 m door leaves just the
    /// tallest person's height under it, and a side is <paramref name="jamb"/> in true metres, less on a door narrower than the sheet. What is on
    /// the leaf is laid out over the opening that leaves. The lamp sits in the middle of the head: green while the structure has power, so a force
    /// field across the open door, and red while it hasn't.
    /// </summary>
    static void DoorFrame(Sheet s, float W, float H, uint leaf, (float U0, float V0, float U1, float V1, uint Col)[] inlays, uint frame = DP, float jamb = 0.12f, float depth = 0.3f,
        float? seam = null, (float X0, float Y0, float X1, float Y1)? window = null)
    {
        // (The sheet's own leaf is drawn jamb to jamb, and up to a head of a jamb and 10 cm.)
        float side = MathF.Min(jamb, s.TrueX(jamb)), head = H / 50f, sill = s.TrueY(0.003f), top = H - head, taller = top / (H - jamb - 0.1f), wider = (W / 2 - side) / (W / 2 - jamb);
        float Wide(float x) => W / 2 + (x - W / 2) * wider;
        inlays = inlays.Select(i => i with { U0 = Wide(i.U0), V0 = i.V0 * taller, U1 = Wide(i.U1), V1 = i.V1 * taller }).ToArray();
        if (seam is float drawnAt) seam = drawnAt * taller;
        if (window is { } was) window = (Wide(was.X0), was.Y0 * taller, Wide(was.X1), was.Y1 * taller);
        // Each half slides into a slot in the frame (owner, 17 Dec: "some hint of recesses on the innerside of the door frame"), a little narrower than it, so it covers it.
        float jambed = side * s.TrueW / W, headed = s.TrueH / 50f, open = s.TrueH - headed;
        // (What takes the slots runs past the other pieces at the corners, so a half's edge lies inside it there.)
        float post = seam == null ? H : top, beam = seam == null ? side : 0;
        s.Box(0, 0, 0, side, post, 1, frame); if (seam == null) LeafSlot(s.On("+x"), 0.003f, open, depth, jambed);
        s.Box(W - side, 0, 0, W, post, 1, frame); if (seam == null) LeafSlot(s.On("-x"), 0.003f, open, depth, jambed);
        s.Box(side, 0, 0, W - side, sill, 1, frame); if (seam != null) s.Rect("+y", side, depth + 0.03f, W - side, 1 - depth - 0.03f, SlotBack); // (the sill is too thin to cut)
        s.Box(beam, top, 0, W - beam, H, 1, frame); if (seam != null) LeafSlot(s.On("-y"), jambed, s.TrueW - jambed, depth, headed, along: true);
        s.Plane(0, 0, 0, W, H, 1);
        foreach (string f in new[] { "+z", "-z" }) s.Rect(f, W / 2 - 0.15f, H - 0.73f * head, W / 2 + 0.15f, H - 0.27f * head, GRN, true).Finish = DoorLamp;
        // A half reaches the back of its slot and is cut away there; at the sill, too thin for one, it stands on it and is cut away half way in.
        float slot = seam != null ? s.TrueY(SlotDepth(headed)) : s.TrueX(SlotDepth(jambed));
        s.Leaf = true;
        foreach (bool far in new[] { false, true })
        {
            var (x0, y0, x1, y1) = seam is float v ? (side, far ? v : sill, W - side, far ? top + slot : v) : (far ? W / 2 : side - slot, sill, far ? W - side + slot : W / 2, top);
            float end = seam != null ? far ? y1 : y0 - sill / 2 : far ? x1 : x0, reach = end - (seam != null ? far ? y0 : y1 : far ? x0 : x1);
            s.Moving = seam != null ? PartMotion.Leaf(s.Point(0, end, 0), s.Vector(0, reach, 0)) : PartMotion.Leaf(s.Point(end, 0, 0), s.Vector(reach, 0, 0));
            s.Panel(x0, y0, depth, x1, y1, 1 - depth, leaf, inlays, window is { } w && w.X0 > x0 && w.X1 < x1 && w.Y0 > y0 && w.Y1 < y1 ? w : null);
        }
        s.Moving = null;
        s.Leaf = false;
        DoorSides(s, jambed, headed);
    }

    /// <summary>The stripe along each side of a turret's head: amber while it holds its fire for a block of our own.</summary>
    static readonly PartFinish ReadyLamp = new() { Color = CYN, Holding = AMB, Texture = FaceTexture.Smooth };

    static readonly PartFinish DoorLamp = new() { Color = GRN, Unpowered = RED, Texture = FaceTexture.Smooth };

    static void DoorA(Sheet s, float W, float H, float D) =>
        DoorFrame(s, W, H, 0x8b93a3, new[] { (0.12f, 0.9f, W - 0.12f, 0.98f, RED), (W / 2 - 0.02f, 0, W / 2 + 0.02f, H, DP) });

    static void DoorB(Sheet s, float W, float H, float D) =>
        DoorFrame(s, W, H, 0x7d8697, new[] { (0.12f, 0.6f, W - 0.12f, 0.65f, DP), (0.2f, 0.1f, 0.34f, 0.5f, RED) }, seam: 0.625f, window: (0.5f, 1.05f, 1.5f, 1.55f));

    static void DoorC(Sheet s, float W, float H, float D) =>
        DoorFrame(s, W, H, 0x8a8f97, new[]
        {
            (0.2f, 0.4f, W - 0.2f, 0.52f, DK), (0.2f, 0.9f, W - 0.2f, 1.02f, DK), (0.2f, 1.4f, W - 0.2f, 1.52f, DK),
            (0.86f, 0.2f, 1.14f, 1.62f, DP), (0.93f, 0.8f, 1.07f, 1.1f, RED),
        }, 0x5d646f, 0.2f, 0.15f);

    // ==================================================================== LIFE (green)
    /// <summary>Life Support's display, over its working front.</summary>
    static void AirDisplay(Sheet s) => s.Display(0.7f, 2.56f, 1.85f, 2.76f).Gauge(Reading.Air, 0.75f, 2.61f, 1.8f, 2.71f, GRN);

    static void LsA(Sheet s, float W, float H, float D)
    {
        s.Body(); s.Tier(2, H); s.Rect("+z", 0, 0, W, 0.2f, DP); AirDisplay(s);
        // The filter cartridges, each set into the front.
        for (int i = 0; i < 4; i++) { float u = 0.15f + i * 0.45f; s.Recess(Hole("+z", R(u, 0.35f, u + 0.32f, 1.95f), 0.1f, 0x6f7d75)).Pad(u + 0.05f, 0.42f, u + 0.27f, 1.88f, 0.06f, MID); }
        s.Warn(s.TrueW - 0.15f, 2.26f, 0.44f);
        LifeSupportSides(s, "filter cartridges", 0.1f);
    }

    static void LsB(Sheet s, float W, float H, float D)
    {
        s.Body(); s.Tier(2, H); AirDisplay(s); s.Warn(s.TrueW - 0.2f, 3f, 0.56f);
        // Two tanks, floor to roof, a lit collar round each.
        var bay = s.Recess(Hole("+z", R(0.2f, 0.3f, 1.8f, 1.95f), 0.4f));
        foreach (float cx in new[] { 0.6f, 1.4f }) bay.Rod(false, cx, 0.33f, 0.32f, 0.3f, 1.95f, 0xb9c7c0).Rod(false, cx, 0.33f, 0.345f, 1.3f, 1.48f, GRN);
        bay.Rod(false, 1, 0.14f, 0.05f, 0.3f, 1.95f);
        LifeSupportSides(s, "two air tanks", 0.4f);
    }

    static void LsC(Sheet s, float W, float H, float D)
    {
        var h = s.Body(Hole("+z", R(0.2f, 0.3f, 1.8f, 1.95f), 0.14f))[0];
        h.Inlay(R(0.3f, 0.4f, 1.7f, 1.85f), 0x2a8a4c, true);
        AirDisplay(s); s.Tier(2, H); s.Warn(s.TrueW - 0.07f, 1.49f, 0.28f);
        for (int i = 0; i < 6; i++) h.Pad(0.2f, 0.4f + i * 0.25f, 1.8f, 0.5f + i * 0.25f, 0.11f, 0x8a968f); // slats, wall to wall
        LifeSupportSides(s, "its purifier, behind slats", 0.14f);
    }

    // ==================================================================== LOGISTICS (yellow)
    /// <summary>A drum mouth: two spiked drums turning against each other, their spike rings interleaved (owner, 12 Dec: "The decon, and the drills need spikes").</summary>
    static void DecA(Sheet s, float W, float H, float D)
    {
        s.Body(Hole("+z", R(0.25f, 0.45f, 1.75f, 1.65f), 0.8f)); s.Rect("+z", 0, 0, W, 0.15f, DP); s.Rect("+z", 0.25f, 1.74f, 1.75f, 1.86f, YEL);
        const float cz = 1.68f;
        for (int k = 0; k < 2; k++)                                                                                 // lower drum, upper drum
        {
            float cy = k == 0 ? 0.82f : 1.28f, turn = k == 0 ? 0 : MathF.PI / 6;
            s.Layer = -1 + 0.2f * k;
            s.Moving = PartMotion.Spin(s.Point(0, cy, cz), s.Axis(0), k == 0 ? 2.5f : -2.5f);
            s.Frustum(0, cy, cz, 0.13f, 0.13f, 0.25f, 1.75f, DK, 16);                                              // shaft
            for (float x = 0.4f + 0.15f * k; x <= 1.66f; x += 0.3f)
            {
                s.Frustum(0, cy, cz, 0.17f, 0.17f, x - 0.06f, x + 0.06f, 0xaab1bc, 12);                            // a ring of spikes
                for (int i = 0; i < 6; i++)
                {
                    float a = turn + i * MathF.PI / 3;
                    s.Spike(new Vector3(x, cy + 0.16f * MathF.Sin(a), cz + 0.16f * MathF.Cos(a)), new Vector3(0, MathF.Sin(a), MathF.Cos(a)), 0.05f, 0.14f, 0xf2f4f7);
                }
            }
        }
        s.Moving = null; s.Layer = 0;
        DeconSides(s, jaws: false);
    }

    static void DecB(Sheet s, float W, float H, float D)
    {
        s.Body(Hole("+z", R(0.25f, 0.45f, 1.75f, 1.65f), 0.8f)); s.Rect("+z", 0, 0, W, 0.15f, DP); s.Rect("+z", 0.25f, 1.74f, 1.75f, 1.86f, YEL);
        s.Layer = -1; s.Box(0.25f, 0.45f, 1.6f, 1.75f, 0.7f, 1.98f, DK);
        // The jaws chew: the lower teeth rise into the gap and the upper fall, each fixed to its bar.
        s.Moving = PartMotion.Slide(s.Vector(0, 0.025f, 0), 3f, 0);
        for (int i = 0; i < 5; i++) s.Frustum(1, 0.45f + i * 0.275f, 1.8f, 0.14f, 0.01f, 0.66f, 0.975f, 0xd5dae2, 4); // rooted below the bar's top
        s.Moving = PartMotion.Slide(s.Vector(0, -0.025f, 0), 3f, 0);
        for (int i = 0; i < 4; i++) s.Frustum(1, 0.5875f + i * 0.275f, 1.8f, 0.01f, 0.14f, 1.075f, 1.39f, 0xd5dae2, 4);
        s.Moving = null;
        s.Box(0.25f, 1.35f, 1.6f, 1.75f, 1.65f, 1.98f, DK); s.Layer = 0;
        DeconSides(s, jaws: true);
    }

    // ==================================================================== TRAVEL (blue)
    static void WarpA(Sheet s, float W, float H, float D)
    {
        s.Body(Hole("+z", R(0.4f, 0.45f, W - 0.4f, 1.4f), 0.6f)); s.Tier(1, H); s.Rect("+z", 0.6f, 1.6f, W - 1.25f, 1.72f, BLU); s.Warn(s.TrueW - 0.15f, s.TrueH - 0.35f, 0.4f);
        s.Layer = -1;
        for (int i = 0; i < 7; i++) s.Box(0.7f + i * 0.57f, 0.45f, D - 0.45f, 0.9f + i * 0.57f, 1.4f, D - 0.15f, BLU, true, pulse: 1.6f + 0.25f * i); // coils, a running wave
        s.Layer = 0;
        WarpSidesA(s);
    }

    static void WarpB(Sheet s, float W, float H, float D)
    {
        s.Body(); s.Tier(1, H); s.Display(0.3f, 0.55f, 2.7f, 1.35f).Gauge(Reading.Warp, 0.5f, 0.82f, 2.5f, 1.08f, BLU); s.Warn(s.TrueW - 0.15f, s.TrueH - 0.35f, 0.4f);
        WarpSidesB(s);
    }

    static void WarpC(Sheet s, float W, float H, float D)
    {
        s.Body(new[] { 0.8f, 2.2f }.Select(cx => Hole("+z", s.Disc("+z", cx, 1.0f, 0.62f), 1.4f)).ToArray()); s.Tier(1, H); s.Warn(s.TrueW - 0.15f, s.TrueH - 0.35f, 0.4f);
        WarpSidesC(s);
        foreach (float cx in new[] { 0.8f, 2.2f })
        {
            s.Layer = -1; s.Frustum(2, cx, 1.0f, 0.28f, 0.28f, 3.6f, 4.85f, 0xa3aec4, glowCap: BLU);           // coil core, fixed to the bore's back
            s.Layer = -0.5f;
            s.Moving = PartMotion.Spin(s.Point(cx, 1.0f, 0), s.Axis(2), 1.2f);                                     // its rings turn round it
            foreach (float t in new[] { 4.45f, 4.7f }) s.Frustum(2, cx, 1.0f, 0.4f, 0.4f, t, t + 0.12f, BLU, 6, keep: t); // hexagonal collars round the core, near the mouth
            s.Moving = null;
        }
        s.Layer = 0;
    }

    /// <summary>The crystal in its clamps, seen from all four sides (owner, 16 Dec): a floor and a roof on four corner posts, each opening eight-sided; the four sides don't seal, the top and bottom do.</summary>
    static void FoldA(Sheet s, float W, float H, float D)
    {
        const float lo = 0.35f, hi = 2.75f, a = 0.6f, b = 2.4f, c = 0.3f;
        s.Box(0, 0, 0, W, lo, D, ST); s.Warn(s.TrueW - 0.08f, 0.175f, 0.28f); s.Box(0, hi, 0, W, H, D, ST);
        foreach (float x in new[] { 0f, b }) foreach (float z in new[] { 0f, b }) s.Box(x, lo, z, x + a, hi, z + a, ST);
        foreach (float n in new[] { 0f, b }) // the openings' cut corners
            foreach (var (p, q) in new[] { (a, a + c), (b, b - c) })
                foreach (var (v, w) in new[] { (lo, lo + c), (hi, hi - c) })
                {
                    s.Hull(ST, new Vector3(p, v, n), new Vector3(q, v, n), new Vector3(p, w, n), new Vector3(p, v, n + a), new Vector3(q, v, n + a), new Vector3(p, w, n + a)); // front and back
                    s.Hull(ST, new Vector3(n, v, p), new Vector3(n, v, q), new Vector3(n, w, p), new Vector3(n + a, v, p), new Vector3(n + a, v, q), new Vector3(n + a, w, p)); // the flanks
                }
        s.Box(1.25f, lo, 1.25f, 1.75f, 0.7f, 1.75f, DK); s.Box(1.25f, 2.3f, 1.25f, 1.75f, hi, 1.75f, DK); // the clamps, on its floor and under its roof
        s.Moving = PartMotion.Spin(s.Point(1.5f, 0, 1.5f), s.Axis(1), 0.7f);                              // the crystal turns, its glow pulsing
        s.Frustum(1, 1.5f, 1.5f, 0.14f, 0.45f, 0.7f, 1.5f, 0x8fb0ff, 6, glow: true, pulse: 0.5f, keep: 0.7f);
        s.Frustum(1, 1.5f, 1.5f, 0.45f, 0.14f, 1.5f, 2.3f, 0xc4d4ff, 6, glow: true, pulse: 0.5f, keep: 0.7f);
        s.Moving = null;
        s.Plane(0, 0, 0, W, H, D);
        foreach (float u in new[] { 0.28f, 2.5f }) s.Display(u, 0.71f, u + 0.22f, 2.29f).Gauge(Reading.Fold, u + 0.04f, 0.75f, u + 0.18f, 2.25f, BLU, true);
        s.Tier(1, H);
        foreach (string face in new[] { "+z", "-z", "-x", "+x" }) s.Face(face, "the crystal in its clamps");
        FoldClamps(s, 0.28f);
    }

    static void FoldB(Sheet s, float W, float H, float D)
    {
        s.Box(0, 0, 0, W, 0.3f, D, ST); s.Display(0.56f, 0.06f, W - 0.66f, 0.24f).Gauge(Reading.Fold, 0.6f, 0.09f, W - 0.7f, 0.21f, BLU); s.Warn(s.TrueW - 0.1f, 0.3f, 0.5f);
        foreach (var (x, z) in new[] { (0f, 0f), (W - 0.25f, 0f), (0f, D - 0.25f), (W - 0.25f, D - 0.25f) }) s.Box(x, 0.3f, z, x + 0.25f, H, z + 0.25f, DP);
        foreach (var (x0, z0, x1, z1) in new[] { (0.25f, 0f, W - 0.25f, 0.25f), (0.25f, D - 0.25f, W - 0.25f, D), (0f, 0.25f, 0.25f, D - 0.25f), (W - 0.25f, 0.25f, W, D - 0.25f) })
            s.Box(x0, H - 0.25f, z0, x1, H, z1, MID);                                                       // top frame, post to post
        s.Box(1.15f, 0.3f, 1.15f, 1.85f, 0.7f, 1.85f, DK);                                                      // socket, on the base
        s.Moving = PartMotion.Spin(s.Point(1.5f, 0, 1.5f), s.Axis(1), 0.7f);
        s.Frustum(1, 1.5f, 1.5f, 0.3f, 0.85f, 0.7f, 1.5f, 0x8fb0ff, 6, glow: true, pulse: 0.5f, keep: 0.7f);
        s.Frustum(1, 1.5f, 1.5f, 0.85f, 0.1f, 1.5f, 2.6f, 0xc4d4ff, 6, glow: true, pulse: 0.5f, keep: 0.7f);
        s.Moving = null;
        foreach (string face in new[] { "+z", "-z", "-x", "+x", "+y" }) s.Face(face, "the crystal in its socket");
        FoldClamps(s, 0.4f, top: false);
    }

    static void FoldC(Sheet s, float W, float H, float D)
    {
        s.Body(); s.Tier(1, H); s.Warn(s.TrueW - 0.15f, s.TrueH - 0.45f, 0.6f);
        FoldSidesC(s);
    }

    // ==================================================================== TELEPORTER (violet)
    // The owner picked A, the booth (13 Dec); B and C are its other styles (weapons-sheet-src/teleporter_sheet.py). Each has a pad a
    // person stands on with headroom, a collider only where something stands, so the way in is open.

    /// <summary>The pad's and the lights' violet.</summary>
    const uint TPG = 0xc9a6ff;


    /// <summary>
    /// A teleporter's lit pad, round (cx, cz) from t0 to t1 up: violet, and in its block's other mode (its bank can't pay a send) red
    /// with a bolt lit on it.
    /// </summary>
    static void Pad(Sheet s, float cx, float cz, float r, float t0, float t1)
    {
        foreach (bool cap in new[] { false, true })
        {
            s.Mode = cap;
            s.Frustum(1, cx, cz, r, r, t0, t1, cap ? RED : TPG, 28, glowCap: cap ? RED : TPG);
        }
        float h = 0.18f;
        s.Plane(cx - h, t0, cz - h, cx + h, t1, cz + h);
        s.Rect("+y", 0, 0, 2 * h, 2 * h, RED, true).Finish = new PartFinish { Color = RED, Texture = FaceTexture.Smooth, Symbol = DeviceSymbol.Bolt };
        s.Mode = null;
    }

    /// <summary>
    /// A, the booth: an alcove open at the front, its walls each a box of their own so the alcove is open to walk into (a hollowed body
    /// collides whole). Closed at its back, the alcove is a dead end: it seals every face. Its wall strips run down while it sends.
    /// </summary>
    static void TpA(Sheet s, float W, float H, float D)
    {
        s.Face("+z", "the booth, open");
        s.Box(0, 0, 0, W, 0.2f, D, ST); s.Rect("+y", 0.15f, 0, 1.85f, 1.8f, HW);                   // floor
        Sheet.Rec under = s.On("-y", "the pad's seven emitters").Hole(1, 1.1f, 0.74f, 0.13f).Disc(1, 1.1f, 0.16f, 0.05f, MID).Ring(1, 1.1f, 0.07f, 0.12f, 0.11f, LT);
        for (int i = 0; i < 6; i++)
        {
            float a = MathF.Tau * i / 6, u = 1 + 0.45f * MathF.Cos(a), v = 1.1f + 0.45f * MathF.Sin(a);
            under.Disc(u, v, 0.17f, 0.05f, MID).Ring(u, v, 0.07f, 0.12f, 0.11f, LT);
        }
        s.Box(0, 2.6f, 0, W, H, D, ST); s.Rect("-y", 0.15f, 0.2f, 1.85f, D, HW);                  // roof
        Sheet.Rec over = s.On("+y", "the emitter's back, three clamps").Hole(1, 0.95f, 0.78f, 0.28f).Disc(1, 0.95f, 0.56f, 0.1f, MID, 32).Disc(1, 0.95f, 0.42f, 0.17f, DK, 32).Disc(1, 0.95f, 0.14f, 0.26f, LT);
        for (int i = 0; i < 3; i++)
        {
            float a = MathF.PI / 2 + MathF.Tau * i / 3, c = MathF.Cos(a), q = MathF.Sin(a);
            over.Bar(1 + 0.32f * c, 0.95f + 0.32f * q, 1 + 0.74f * c, 0.95f + 0.74f * q, 0.2f, 0.28f, 0.24f, LT);
        }
        s.Rect("+z", 0.15f, 0.12f, 1.85f, 0.26f, VIO, true);                                      // accent over the mouth
        s.Box(0, 0.2f, 0, 0.15f, 2.6f, D, ST); s.Rect("+x", 0, 0, 1.8f, 2.4f, HW);                // flanks
        Sheet.Rec drivers = s.On("-x", "three drivers, one behind each light row").Cut(0.3f, 0.2f, 1.7f, 2.2f, 0.1f);
        for (int i = 0; i < 3; i++)
        {
            float v = 0.42f + i * 0.6f;
            drivers.Pad(0.4f, v, 1.35f, v + 0.36f, 0.03f).Rod(true, v + 0.18f, 0.06f, 0.04f, 1.35f, 1.53f);
            for (int k = 0; k < 7; k++) drivers.Pad(0.46f + k * 0.125f, v, 0.52f + k * 0.125f, v + 0.36f, 0.08f, LT);
        }
        drivers.Pad(1.5f, 0.2f, 1.62f, 2.2f, 0.07f, MID);
        s.Box(1.85f, 0.2f, 0, W, 2.6f, D, ST); s.Rect("-x", 0.2f, 0, D, 2.4f, HW);
        Sheet.Rec conduit = s.On("+x", "the conduit from the emitter to the pad").Cut(0.3f, 0.2f, 1.7f, 2.2f, 0.1f).Rod(false, 1, 0.1f, 0.085f, 0.95f, 1.55f);
        for (int i = 0; i < 4; i++) conduit.Pad(0.88f, 1.06f + i * 0.11f, 1.12f, 1.11f + i * 0.11f, 0.088f, LT);
        foreach (var (v, r) in new[] { (0.66f, 0.38f), (1.78f, 0.3f) })                           // the pad's ring below, the emitter's above
            conduit.Ring(1, v, r - 0.12f, r, 0.07f, LT, 32).Disc(1, v, r - 0.2f, 0.06f).Bar(1 - r + 0.02f, v, 1 + r - 0.02f, v, 0.06f, 0.06f, 0.045f, MID);
        foreach (int way in new[] { -1, 1 }) conduit.Bar(1 + way * 0.37f, 0.74f, 1 + way * 0.29f, 1.71f, 0.07f, 0.07f, 0.04f, MID);
        s.Box(0.15f, 0.2f, 0, 1.85f, 2.6f, 0.2f, ST); s.Rect("+z", 0, 0, 1.7f, 2.4f, HB);        // back
        Sheet.Rec rings = s.On("-z", "phase rings, three feeds").Cut(0.15f, 0.3f, 1.55f, 2.25f, 0.13f);
        for (int i = 0; i < 3; i++)
        {
            float a = MathF.PI / 2 + MathF.Tau * i / 3, c = MathF.Cos(a), q = MathF.Sin(a);
            rings.Bar(0.85f + 0.1f * c, 1.2f + 0.1f * q, 0.85f + 0.56f * c, 1.2f + 0.56f * q, 0.12f, 0.12f, 0.07f, MID).Disc(0.85f + 0.56f * c, 1.2f + 0.56f * q, 0.12f, 0.115f);
        }
        rings.Ring(0.85f, 1.2f, 0.5f, 0.62f, 0.09f, LT, 36).Ring(0.85f, 1.2f, 0.24f, 0.34f, 0.09f, LT).Disc(0.85f, 1.2f, 0.14f, 0.08f).Pad(0.79f, 1.76f, 0.91f, 2.25f, 0.071f, MID);
        s.Frustum(1, 1.0f, 1.1f, 0.7f, 0.7f, 0.2f, 0.26f, DK, 28);
        Pad(s, 1.0f, 1.1f, 0.58f, 0.26f, 0.28f);
        s.Layer = -1;
        s.Frustum(1, 1.0f, 1.1f, 0.5f, 0.5f, 2.6f, 2.52f, TPG, 28, glowCap: TPG);                // emitter, lit face down
        for (int row = 0; row < 3; row++)
        {
            float y = 0.7f + 0.6f * row;
            s.Moving = PartMotion.Slide(s.Vector(0, -0.25f, 0), 3f, -2.1f * row);                  // each row a third behind the one above: they run down
            foreach (var (x0, x1) in new[] { (0.15f, 0.21f), (1.79f, 1.85f) }) s.Box(x0, y, 0.5f, x1, y + 0.08f, 1.8f, TPG, true);
        }
        s.Moving = null; s.Layer = 0;
    }

    /// <summary>
    /// B, the glass tube between a plinth and a cap on four posts; its two glass doors stand slid round behind it, so its front is the
    /// way in (glass can't move in the block shader). The doors are solid, a collider a flat step, so nothing walks through them from
    /// behind and the pad stays clear. Air runs round the tube between the posts: it seals its top and bottom. A ring of light rises
    /// while it sends.
    /// </summary>
    static void TpB(Sheet s, float W, float H, float D)
    {
        s.Face("+z", "the tube, open");
        s.Box(0, 0, 0, W, 0.25f, D, ST); s.Rect("+z", 0.3f, 0.08f, 1.7f, 0.17f, VIO, true);
        s.On("-y", "the pad's coil, six magnets").Hole(1, 1, 0.8f, 0.14f).Ring(1, 1, 0.5f, 0.66f, 0.07f, LT, 32).Spokes(1, 1, 0.22f, 0.76f, 6, 0.2f, 0.24f, 0.12f, 0, MID).Disc(1, 1, 0.24f, 0.1f).Disc(1, 1, 0.1f, 0.125f, LT, 6);
        TubeSides(s, 0.05f, 0.2f, true);
        s.Box(0, 2.65f, 0, W, H, D, ST); s.Rect("+z", 0.3f, 0.13f, 1.7f, 0.22f, VIO, true);
        Sheet.Rec cap = s.On("+y", "the emitter's coils, four in a square").Cut(0.25f, 0.25f, 1.75f, 1.75f, 0.2f);
        foreach (float u in new[] { 0.63f, 1.37f }) foreach (float v in new[] { 0.63f, 1.37f }) cap.Ring(u, v, 0.14f, 0.3f, 0.14f, LT).Disc(u, v, 0.08f, 0.17f);
        cap.Pad(0.93f, 0.25f, 1.07f, 1.75f, 0.08f, MID).Pad(0.25f, 0.93f, 1.75f, 1.07f, 0.07f, MID).Disc(1, 1, 0.16f, 0.12f).Disc(1, 1, 0.07f, 0.16f, LT, 6);
        TubeSides(s, 0.1f, 0.25f, false);
        foreach (var (x, z) in new[] { (0f, 0f), (W - 0.2f, 0f), (0f, D - 0.2f), (W - 0.2f, D - 0.2f) }) s.Box(x, 0.25f, z, x + 0.2f, 2.65f, z + 0.2f, DP);
        Pad(s, 1.0f, 1.0f, 0.7f, 0.25f, 0.29f);
        const int Steps = 16;
        for (int i = 0; i < Steps; i++)                                                              // the two doors, parked round the back
            s.Band(1, 1.0f, 1.0f, 0.9f, 0.25f, 2.65f, MathF.PI * (1 + i / (float)Steps), MathF.PI * (1 + (i + 1) / (float)Steps), Glazing, 1);
        s.Layer = -1;
        s.Moving = PartMotion.Slide(s.Vector(0, 1.0f, 0), 2.4f, 0f);
        s.Frustum(1, 1.0f, 1.0f, 0.85f, 0.85f, 1.42f, 1.48f, TPG, 32, caps: false, glow: true);
        s.Moving = null; s.Layer = 0;
    }

    /// <summary>The glass tube's plinth's or cap's three other sides, on the last box drawn from v0 to v1 up: power leads behind, cooling to its right, fuses to its left.</summary>
    static void TubeSides(Sheet s, float v0, float v1, bool name)
    {
        Sheet.Rec leads = s.On("-z", name ? "its power leads, foot and cap" : null).Cut(0.5f, v0, 1.5f, v1, 0.08f);
        foreach (float u in new[] { 0.75f, 1.25f }) leads.Ring(u, (v0 + v1) / 2, 0.03f, 0.06f, 0.06f, MID);
        s.On("-x", name ? "cooling louvres, foot and cap" : null).Cut(0.4f, v0, 1.6f, v1, 0.08f).Louvre(false, 0.43f, v0, 1.57f, v1, 10);
        Sheet.Rec fuses = s.On("+x", name ? "fuse drawers, foot and cap" : null).Cut(0.6f, v0, 1.4f, v1, 0.06f);
        foreach (float u in new[] { 0.63f, 1.015f }) fuses.Pad(u, v0 + 0.025f, u + 0.355f, v1 - 0.025f, 0.03f, MID).Pad(u + 0.11f, v0 + 0.06f, u + 0.245f, v0 + 0.09f, 0.048f, LT);
    }

    /// <summary>
    /// C, the ring gate: three halos on two side posts over an open pad, each halo touching both posts. Open on four sides: it seals its
    /// bottom. Its halos spin and a ring of light runs up while it sends.
    /// </summary>
    static void TpC(Sheet s, float W, float H, float D)
    {
        s.Face("+z", "three halos over a pad");
        s.Box(0, 0, 0, W, 0.2f, D, ST); s.Rect("+z", 0.3f, 0.06f, 1.7f, 0.14f, VIO, true);
        Sheet.Rec sole = s.On("-y", "the pad's coil, ring in ring").Hole(1, 1, 0.8f, 0.1f);
        foreach (float r in new[] { 0.3f, 0.5f, 0.7f }) sole.Ring(1, 1, r - 0.1f, r, 0.075f, LT, 32);
        sole.Bar(1, 0.24f, 1, 1.76f, 0.12f, 0.12f, 0.045f, MID).Disc(1, 1, 0.12f, 0.085f);
        s.On("-z", "its feed, a cover each side").Cut(0.4f, 0.04f, 1.6f, 0.16f, 0.07f).Pad(0.45f, 0.065f, 0.8f, 0.135f, 0.03f, MID).Pad(1.2f, 0.065f, 1.55f, 0.135f, 0.03f, MID).Ring(1, 0.1f, 0.025f, 0.05f, 0.05f, LT);
        s.On("-x", "a post, its cable up from the pad").Cut(0.3f, 0.04f, 1.7f, 0.16f, 0.07f).Louvre(false, 0.33f, 0.04f, 1.67f, 0.16f, 12);
        s.On("+x", "a post, its halos' motors").Cut(0.5f, 0.04f, 1.5f, 0.16f, 0.06f).Pad(0.55f, 0.065f, 1.45f, 0.135f, 0.03f, MID).Pad(0.9f, 0.085f, 1.1f, 0.115f, 0.048f, LT);
        s.Box(0, 0.2f, 0.85f, 0.15f, 2.9f, 1.15f, DP);                                                     // side posts
        Sheet.Rec cable = s.On("-x").Cut(0.07f, 0.1f, 0.23f, 2.6f, 0.06f).Rod(false, 0.15f, 0.05f, 0.03f, 0.1f, 2.6f, LT);
        for (int i = 0; i < 4; i++) cable.Pad(0.07f, 0.45f + i * 0.55f, 0.23f, 0.51f + i * 0.55f, 0.048f, MID);
        s.Box(W - 0.15f, 0.2f, 0.85f, W, 2.9f, 1.15f, DP);
        var motors = s.On("+x");
        foreach (float v in new[] { 2f, 2.3f, 2.6f }) motors.Hole(0.15f, v, 0.11f, 0.07f).Disc(0.15f, v, 0.08f, 0.03f, MID).Disc(0.15f, v, 0.035f, 0.055f, ORN, 6); // a halo's middle each
        s.Box(0, 2.9f, 0.85f, W, 3.0f, 1.15f, DP);                                                         // crossbar
        var bar = s.On("+y", "the crossbar, its two lifting eyes");
        foreach (float u in new[] { 0.35f, 1.65f }) bar.Hole(u, 0.15f, 0.1f, 0.06f).Bar(u - 0.1f, 0.15f, u + 0.1f, 0.15f, 0.04f, 0.04f, 0.04f, LT);
        Pad(s, 1.0f, 1.0f, 0.7f, 0.2f, 0.24f);
        s.Layer = -1;
        // Over a 1.8 m sleeper's head standing on the pad (its top 0.24 m), with headroom; each touching both posts, under the crossbar.
        foreach (var (y, rate) in new[] { (2.15f, 1.2f), (2.45f, -1.6f), (2.75f, 2f) })
        {
            s.Moving = PartMotion.Spin(s.Point(1.0f, y, 1.0f), s.Axis(1), rate);
            s.Frustum(1, 1.0f, 1.0f, 0.85f, 0.85f, y, y + 0.1f, LT, 32, caps: false);
            s.Frustum(1, 1.0f, 1.0f, 0.84f, 0.84f, y + 0.03f, y + 0.07f, TPG, 32, caps: false, glow: true);
        }
        s.Moving = PartMotion.Slide(s.Vector(0, 1.1f, 0), 2.4f, 0f);
        s.Frustum(1, 1.0f, 1.0f, 0.6f, 0.6f, 1.42f, 1.48f, TPG, 32, caps: false, glow: true);
        s.Moving = null; s.Layer = 0;
    }

    // ==================================================================== CRYOPOD
    /// <summary>The top of a cryopod's base over its block's bottom, m: where a sleeper in it stands.</summary>
    public const float CryopodFloor = 0.05f;

    /// <summary>The inner faces of a cryopod's flanks either side of its middle, and its roof's underside over its block's bottom, m.</summary>
    public const float CryopodInner = 0.41f, CryopodRoof = 2.125f;

    /// <summary>
    /// A cryopod's roof's front band, its block's middle out (m): its middle's height and the face's depth; and its marks' screen's
    /// middle across it from starboard (the sheet's x), where a pod's slot is marked on the pane.
    /// </summary>
    public const float CryopodBand = 2.185f, CryopodFace = 0.49f, CryopodMarks = 0.3f;

    /// <summary>
    /// The cryopod (F8; owner, 25 Nov: "the cryopod we start the game in, reused"; 15 Dec: it respawns you and, while you
    /// stand in it, heals you gradually), a sleeper's wake point: the start bunker's pod as built, an upright capsule
    /// of a dark base and roof, two flanks and a back, its glass lid shut across the front, made a block: 1x3x1 at the back of its 1x3x2 cells, the front ones
    /// empty and its own (owner, 18 Dec: "keep the block in front of the cryo pod as occupied space"), where the lid swings and a sleeper steps out (its 4 cm roof and base
    /// lips trimmed to 1 m; it stands 2.245 m of the 3). The lid slides round behind its port flank as it opens (owner, 15 Dec: "Slides
    /// round"), drawn where it stands open as a door slid open is: the flanks stand 4 cm in from the box's sides so it lies in the box, running
    /// in the base and under the roof as in a track, against the flank's outer face. Shut, the lid is clear glass while the pod works and frosted when it is
    /// dead (its other mode); the status lamp's readout on its screen in the roof's front, cold blue or a dull red, the same. Every piece stands on the base
    /// and under the roof, touching them; walls that meet, meet (owner, 15 Dec: "I see gapes in the polygons here"): the back runs
    /// across the flanks' ends, the flanks start at its front face, and the shut lid closes onto the flanks' inner faces. The base
    /// is the back cell's whole floor, the step in; it seals the bottom there. It wears the cryo sign and the healing heart side by side (owner, 15 Dec): on
    /// its lid's glass at a sleeper's chest, for who comes to its front, and on each flank's upper panel at eye height, for who comes from the side. Port is the sheet's +x (a sleeper standing in it facing out has it on the left).
    /// </summary>
    static void Cryopod(Sheet s, float W, float H, float D)
    {
        const uint Shell = 0x8d99ae, Panel = 0x7d899e, Lips = 0x1b263b, Live = 0x48cae4, Dead = 0x6a040f;
        const uint Cold = 0xcfefff, Unlit = 0x4a5262;
        const float baseTop = CryopodFloor, roof = CryopodRoof, top = 2.245f, z0 = 0.5f - CryopodFace, z1 = 0.5f + CryopodFace; // the roof's lips 1 cm in
        const float fOut = 0.04f, fIn = 0.5f - CryopodInner;                                                       // a flank 5 cm thick, its outer face 4 cm in
        const float back = 0.12f;                                                                           // the back's front face, where the flanks start
        const float Sunk = 0.025f;                     // the flanks' panels: past 2 cm, so the lid slid open over the port one leaves no slit
        const float OnLid = 0.2f;                      // its two signs, side by side in the lid's glass and nowhere else (owner, 17 and 18 Dec)
        // The body's relief, the box whole behind each recess: the base's toe groove across the front, a sunk panel in the back's
        // inner face, two in each flank's outer face (under the lid where it lies open), the cold light let into the roof's underside.
        s.Box(0, 0, 0, W, baseTop, 1f, Lips);                                                               // base, the whole floor of its back cell
        s.Recess(new Sheet.Hollow("+z", R(fOut, 0.012f, W - fOut, 0.037f), 0.02f, Lips, Lips));
        s.On("+z", "the pod, its glass lid");
        s.On("-y", "its feet, the meltwater drain").Cut(0.08f, 0.08f, 0.92f, 0.92f, 0.032f).Pad(0.13f, 0.08f, 0.25f, 0.92f, 0.02f, MID).Pad(0.75f, 0.08f, 0.87f, 0.92f, 0.02f, MID).Ring(0.5f, 0.5f, 0.06f, 0.12f, 0.02f, LT);
        s.Box(fOut, baseTop, 0.06f, W - fOut, roof, back, Shell);                                           // back, across the flanks' ends
        s.Recess(new Sheet.Hollow("+z", R(0.13f, 0.25f, 0.79f, 1.85f), 0.02f, Panel, Panel));
        // To and fro: each run across reaches the far sides of the risers, and each riser stands on the run below and holds up the
        // one above it, touching, never passing into them.
        Sheet.Rec cold = s.On("-z", "the cold pipe, to and fro, its pump").Cut(0.08f, 0.62f, 0.84f, 1.98f, 0.03f);
        const float pipe = 0.02f;
        for (int i = 0; i < 9; i++)
        {
            float v = 0.72f + i * 0.145f;
            cold.Rod(true, v, 0.028f, pipe, 0.16f - pipe, 0.76f + pipe, LT);
            if (i < 8) cold.Rod(false, i % 2 == 0 ? 0.76f : 0.16f, 0.028f, pipe, v + pipe, v + 0.145f - pipe, LT);
        }
        // Its pump: a motor in a low collar, its inside the motor's own outline, so the two touch and neither passes into the other; a
        // bracket from the collar to the pump's head, butting against each.
        s.On("-z").Cut(0.08f, 0.1f, 0.84f, 0.54f, 0.03f).Ring(0.37f, 0.32f, 0.09f, 0.14f, 0.012f, DK, 16).Disc(0.37f, 0.32f, 0.09f, 0.02f, MID, 16).Pad(0.51f, 0.28f, 0.66f, 0.36f, 0.01f, MID).Disc(0.72f, 0.32f, 0.06f, 0.02f, LT);
        foreach (var (x0, x1, face) in new[] { (fOut, fIn, "-x"), (W - fIn, W - fOut, "+x") })            // starboard flank, port flank
        {
            s.Box(x0, baseTop, back, x1, roof, 0.95f, Shell); s.On(face, "its two sunk panels");
            s.Recess(new Sheet.Hollow(face, R(0.1f, 0.2f, 0.73f, 0.95f), Sunk, Panel, Panel));
            s.Recess(new Sheet.Hollow(face, R(0.1f, 1.05f, 0.73f, 1.875f), Sunk, Panel, Panel));
        }
        s.Box(0, roof, z0, W, top, z1, Lips);                                                               // roof: its front band
        Sheet.Rec ports = s.On("+y", "three coolant ports").Hole(0.5f, 0.49f, 0.33f, 0.075f);
        for (int i = 0; i < 3; i++)
        {
            float a = -MathF.PI / 2 + MathF.Tau * i / 3;
            ports.Ring(0.5f + 0.17f * MathF.Cos(a), 0.49f + 0.17f * MathF.Sin(a), 0.045f, 0.095f, 0.058f, LT);
        }
        var light = s.Recess(new Sheet.Hollow("-y", R(0.2f, 0.29f, 0.8f, 0.79f), 0.02f, Lips, Lips));
        s.Mode = false; light.Inlay(R(0.21f, 0.3f, 0.79f, 0.78f), Cold, true);
        s.Mode = true; light.Inlay(R(0.21f, 0.3f, 0.79f, 0.78f), Unlit);
        s.Mode = null;
        // Its two screens set into the band (owner, 12 Dec: "Screens are set into a face"), a pane a shallow bezel round it: the status
        // lamp's to port, its readout cold blue or a dull red; its slot's marks' to starboard (the pod's own, drawn on the pane).
        foreach (float u in new[] { CryopodMarks, 1 - CryopodMarks })
        {
            var pane = s.Display(u - 0.14f, 0.025f, u + 0.14f, 0.095f);
            if (u == CryopodMarks) continue;
            s.Mode = false; pane.Inlay(R(u - 0.09f, 0.045f, u + 0.09f, 0.075f), Live, true);
            s.Mode = true; pane.Inlay(R(u - 0.09f, 0.045f, u + 0.09f, 0.075f), Dead, true);
            s.Mode = null;
        }
        // The lid, shut across the front onto the flanks (it collides only shut). Opening, it swings out a quarter turn about its port
        // edge, then slides back into its recess along the port flank's outer face, 2 mm off it (owner, 18 Dec: "swing outward and then
        // slide into a recess along the chamber"); shutting, the same way back. One model, moved by how far open the pod stands.
        // A real pane, 36 mm thick (owner, 18 Dec: "the glass door should be more than a pixel thick"): the most its recess holds, 2 mm
        // clear of the flank and of the box's side; its edge ground 25 mm round, so its thickness shows as it swings and from the side
        // (past 2 cm: the clear pane is never a slit's width from the flanks, base or roof round it). Shut, it laps 15 mm in between
        // the flanks, its sides against their inner faces (owner, 18 Dec: "Yes, set it back"), 19 mm in from the roof's lip.
        const float lidT = 0.036f, lidZ0 = 0.935f, lidZ1 = lidZ0 + lidT, rim = 0.025f;
        float lidOut = W - fOut + 0.002f;                                              // its inner face against the flank, open
        s.Leaf = true;
        s.Moving = PartMotion.Lid(s.Point(lidOut + lidT / 2f, 0f, (lidZ0 + lidZ1) / 2f), s.Vector(0f, 1f, 0f), s.Vector(0f, 0f, -0.915f));
        s.Mode = false;                                                                // working: clear, its edge ground
        s.Box(fIn + rim, baseTop + rim, lidZ0, W - fIn - rim, roof - rim, lidZ1, LidGlass); Signs(LidGlass, rim);
        s.Box(fIn, baseTop, lidZ0, fIn + rim, roof, lidZ1, Frosted);
        s.Box(W - fIn - rim, baseTop, lidZ0, W - fIn, roof, lidZ1, Frosted);
        s.Box(fIn + rim, baseTop, lidZ0, W - fIn - rim, baseTop + rim, lidZ1, Frosted);
        s.Box(fIn + rim, roof - rim, lidZ0, W - fIn - rim, roof, lidZ1, Frosted);
        s.Mode = true; s.Box(fIn, baseTop, lidZ0, W - fIn, roof, lidZ1, Frosted); Signs(Frosted, 0f); // dead: frosted through
        s.Mode = null; s.Moving = null;
        s.Leaf = false;

        // Its two signs printed in the glass itself, partly see-through (owner, 18 Dec: "ONE THE GLASS, perhaps semi-transparent, not
        // on a plaque"), at a sleeper's chest (17 Dec: "Put them about chest height": a 1.8 m body's chest is fullest 1.37 m over its feet),
        // on the pane just made, its lower left <paramref name="inset"/> in from the lid's.
        void Signs(uint glass, float inset)
        {
            float mid = (W - 2 * fIn) / 2f - inset, chest = 1.37f - inset;
            s.Sign("+z", "cryo", mid - 0.11f, chest, OnLid, glass); s.Sign("+z", "medical", mid + 0.11f, chest, OnLid, glass);
        }
    }

    /// <summary>
    /// A look's drawing frame and what it has made: the scripts' scene (boxes, round pieces, wedges, decals, hollows) in sheet
    /// metres, each piece turned into box units on the type.
    /// </summary>
    public sealed partial class Sheet
    {
        public readonly List<Part> Parts = new(), Detail = new();
        public readonly float W, H, D;
        /// <summary>Below 0: drawn inside a hollow (the sheet's negative layers), so detail, hidden with its face.</summary>
        public float Layer;
        /// <summary>Pieces made while set are fine detail on what they're fixed to (a harvester's blades).</summary>
        public bool Fine;
        /// <summary>How the pieces made while set move (none: still).</summary>
        public PartMotion? Moving;
        /// <summary>Pieces made while set are a door's leaf: there only while it is closed.</summary>
        public bool Leaf;
        /// <summary>Pieces made while set are body in their own colour (a housing, a door's leaf): they take the block's paint.</summary>
        public bool Coat;
        /// <summary>Pieces made while set show only in the block's main mode (false) or only in its other mode (true).</summary>
        public bool? Mode;
        /// <summary>A living fitting's form: how it joins its like neighbours (<see cref="Joins"/>), which its builder draws.</summary>
        public int Form;

        // Where a builder's own frame lies in the look's (the sheet's put): turned by quarter turns about y (1 faces -x), moved,
        // then mirrored in x across the box. An island's two runs, a wall piece set against the back of its cells, a corner's mirror.
        int _turn;
        float _tw, _td;
        Vector3 _move;
        bool _mirror;

        /// <summary>Sets where the builder's frame lies from here on: a piece <paramref name="w"/> by <paramref name="d"/> turned, moved by (x, z) and mirrored.</summary>
        public void Frame(int turn = 0, float w = 0, float d = 0, float x = 0, float z = 0, bool mirror = false) =>
            (_turn, _tw, _td, _move, _mirror) = (turn & 3, w, d, new Vector3(x, 0, z), mirror);

        Vector3 Framed(Vector3 p)
        {
            var (x, z) = _turn switch { 1 => (_td - p.Z, p.X), 2 => (_tw - p.X, _td - p.Z), 3 => (p.Z, _tw - p.X), _ => (p.X, p.Z) };
            Vector3 q = new Vector3(x, p.Y, z) + _move;
            return _mirror ? q with { X = W - q.X } : q;
        }

        Vector3 FramedVector(Vector3 v) => Framed(v) - Framed(Vector3.Zero);

        readonly Vector3 _drawn, _true, _ex, _ey, _ez;
        readonly Vector3 _k, _off; // sheet metres to true metres: scaled by _k, then moved by _off
        readonly int _tier;
        Slab _on;
        Dir? _hollow;

        public Sheet(BlockType t, Dir front, Vector3? drawn, string even = "")
        {
            _ez = front.Normal();
            _ey = front.Axis() == 1 ? -Vector3.UnitZ : Vector3.UnitY;
            _ex = Vector3.Cross(_ey, _ez);
            Vector3 size = t.Size.ToVector3();
            _true = new Vector3(MathF.Abs(Vector3.Dot(_ex, size)), MathF.Abs(Vector3.Dot(_ey, size)), MathF.Abs(Vector3.Dot(_ez, size)));
            _drawn = drawn ?? _true;
            (W, H, D) = (_drawn.X, _drawn.Y, _drawn.Z);
            _k = _true / _drawn;
            if (even.Length > 0)
            {
                float k = even.Min(a => Geometry.Get(_k, a - 'x'));
                foreach (char a in even) _k = Geometry.Set(_k, a - 'x', k);
            }
            _off = (_true - _drawn * _k) * 0.5f;
            _tier = TierOf(t);
            _type = t;
            _warnings = Warnings(t).ToArray();
        }

        /// <summary>A sheet point in the type's box units.</summary>
        public Vector3 Point(float x, float y, float z)
        {
            Vector3 q = (Framed(new Vector3(x, y, z)) * _k + _off) / _true - new Vector3(0.5f);
            return _ex * q.X + _ey * q.Y + _ez * q.Z;
        }

        /// <summary>A sheet displacement (metres) in box units.</summary>
        public Vector3 Vector(float x, float y, float z)
        {
            Vector3 q = FramedVector(new Vector3(x, y, z)) * _k / _true;
            return _ex * q.X + _ey * q.Y + _ez * q.Z;
        }

        /// <summary>A sheet axis (0 x, 1 y, 2 z) in the type's frame.</summary>
        public Vector3 Axis(int a) => a == 0 ? _ex : a == 1 ? _ey : _ez;

        Vector3 Normal(Vector3 sheetNormal) => TrueNormal(sheetNormal / _k);

        /// <summary>A normal at the true size, in the sheet's axes, carried into the box.</summary>
        Vector3 TrueNormal(Vector3 trueNormal)
        {
            Vector3 n = trueNormal * _true;
            return Vector3.Normalize(_ex * n.X + _ey * n.Y + _ez * n.Z);
        }

        Dir FaceDir(string face)
        {
            Vector3 f = FramedVector(Geometry.Set(Vector3.Zero, face[1] - 'x', face[0] == '+' ? 1 : -1));
            Vector3 n = _ex * f.X + _ey * f.Y + _ez * f.Z;
            return Dirs.Closest(n);
        }

        // ---- pieces ---------------------------------------------------------------------------------------------------

        static readonly Dictionary<(uint, bool, float), PartFinish> Finishes = new();

        /// <summary>Frosted glass's finish: its colour, its surface ribbed (the glass shader frosts a ribbed pane).</summary>
        static readonly PartFinish FrostedGlass = new() { Color = Frosted, Texture = FaceTexture.Ribbed };

        /// <summary>A clear sheet's finish: its colour, its surface plates (the glass shader draws a plates pane as one sheet, unframed).</summary>
        static readonly PartFinish ClearSheet = new() { Color = LidGlass, Texture = FaceTexture.Plates };

        static PartFinish FinishOf(uint col, bool glow, float pulse)
        {
            lock (Finishes)
            {
                if (!Finishes.TryGetValue((col, glow, pulse), out PartFinish f))
                    Finishes[(col, glow, pulse)] = f = new PartFinish { Color = col, Texture = FaceTexture.Smooth, Anim = pulse > 0 ? LightAnim.Pulse : LightAnim.Steady, Speed = pulse > 0 ? pulse : 0.5f };
                return f;
            }
        }

        Part Add(List<Polygon> polygons, uint col, bool glow, float pulse = 0f, Dir? mount = null, bool detail = false)
        {
            var points = polygons.SelectMany(p => p.Points).ToArray();
            bool body = (col == ST || Coat) && !glow;
            bool glass = col is Glazing or Frosted or LidGlass;
            var part = new Part
            {
                Polygons = polygons, Min = points.Aggregate(Vector3.Min), Max = points.Aggregate(Vector3.Max),
                Style = body ? PartStyle.Body : glass ? PartStyle.Glass : glow || pulse > 0 ? PartStyle.Glow : PartStyle.Dark,
                Finish = col == Frosted ? FrostedGlass : col == LidGlass ? ClearSheet : FinishOf(col, glow, pulse),
                Motion = Moving,
                ClosedOnly = Leaf,
                MainOnly = Mode == false,
                AltOnly = Mode == true,
            };
            if (Moving is { Kind: MotionKind.Pulse } m && part.Style == PartStyle.Glow) part.Finish = FinishOf(col, true, m.Rate);
            bool inside = detail || Layer < 0 || Fine;
            if (inside) part.Mount = mount ?? (Layer < 0 ? _hollow : null);
            (inside ? Detail : Parts).Add(part);
            return part;
        }

        /// <summary>Sheet metres for a true length across the box (a thin jamb stays thin on every size).</summary>
        public float TrueX(float metres) => metres / _k.X;

        /// <summary>Sheet metres for a true length up the box (a 3 mm sill stays 3 mm on every size).</summary>
        public float TrueY(float metres) => metres / _k.Y;

        /// <summary>Sets the box that face pieces (<see cref="Decal"/>) lie on, without drawing it.</summary>
        public void Plane(float x0, float y0, float z0, float x1, float y1, float z1) => _on = new Slab(x0, y0, z0, x1, y1, z1);

        /// <summary>The convex hull of sheet points.</summary>
        /// <summary>A four-sided spike, fine detail on what it is fixed to: a square base of half-width r centred at <paramref name="at"/>, its point length along d.</summary>
        public Part Spike(Vector3 at, Vector3 d, float r, float length, uint col)
        {
            d = Vector3.Normalize(d);
            Vector3 a = Vector3.Normalize(Vector3.Cross(d, MathF.Abs(d.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX)), b = Vector3.Cross(d, a);
            bool fine = Fine;
            Fine = true;
            Part spike = Hull(col, at + r * (a + b), at + r * (b - a), at - r * (a + b), at + r * (a - b), at + length * d);
            Fine = fine;
            return spike;
        }

        public Part Hull(uint col, params Vector3[] points) => Hull(col, false, points);

        /// <summary>The convex hull of sheet points, lit if <paramref name="glow"/>.</summary>
        public Part Hull(uint col, bool glow, params Vector3[] points) => Add(Geometry.ConvexHull(points.Select(p => Point(p.X, p.Y, p.Z)).ToList()), col, glow);

        public Part Box(float x0, float y0, float z0, float x1, float y1, float z1, uint col, bool glow = false, float pulse = 0f)
        {
            _on = new Slab(x0, y0, z0, x1, y1, z1);
            var points = new List<Vector3>();
            foreach (float x in new[] { x0, x1 }) foreach (float y in new[] { y0, y1 }) foreach (float z in new[] { z0, z1 }) points.Add(Point(x, y, z));
            Part part = Add(Geometry.ConvexHull(points), col, glow, pulse);
            // The whole block's own box: its edges are crimped, as drawn only.
            if (part.Motion == null && part.Style != PartStyle.Glass && points.All(p => Dirs.All.Count(d => Vector3.Dot(p, d.Normal()) > 0.5f - 1e-4f) == 3))
                (part.Shown, _crimped) = (Crimped(), _on);
            return part;
        }

        /// <summary>The box its crimped edges are cut on (<see cref="Crimp"/>), once it is drawn.</summary>
        Slab? _crimped;

        /// <summary>The whole block with every edge cut (<see cref="Crimp"/>), the same on any size.</summary>
        List<Polygon> Crimped()
        {
            var points = new List<Vector3>();
            foreach (int x in new[] { -1, 1 }) foreach (int y in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
                for (int k = 0; k < 3; k++) // each corner's three points, one on each face there
                {
                    Vector3 cut = new(k == 0 ? 0 : Crimp, k == 1 ? 0 : Crimp, k == 2 ? 0 : Crimp), q = new Vector3(x, y, z) * (new Vector3(0.5f) - cut / _true);
                    points.Add(_ex * q.X + _ey * q.Y + _ez * q.Z);
                }
            return Geometry.ConvexHull(points);
        }

        /// <summary>An outline on the last box's face, stopped at the crimp where that box's edges are cut: a band that runs to an edge ends at the cut.</summary>
        (float U, float V)[] ToCrimp(string face, (float U, float V)[] outline)
        {
            if (_crimped != _on) return outline;
            var (eu, ev, _) = FaceAxes(face);
            float cu = Crimp / Vector3.Dot(Vector3.Abs(eu), _k), cv = Crimp / Vector3.Dot(Vector3.Abs(ev), _k);
            float wide = Vector3.Dot(Vector3.Abs(eu), _drawn), high = Vector3.Dot(Vector3.Abs(ev), _drawn);
            return CoverGeometry.Clip(outline.Select(p => new Vector2(p.U, p.V)).ToList(), cu, cv, wide - cu, high - cv).Select(p => (p.X, p.Y)).ToArray();
        }

        /// <summary>
        /// A box in the block's paint with rectangles inlaid on its front and back, each in its place on the whole face (u from its left
        /// seen from that side, sheet metres), the later over the earlier and what is past the box left off, and a window through it if
        /// given one. The two faces are laid out as a grid of rectangles, so nothing lies on anything and a straight cut across the box
        /// leaves every colour in its place.
        /// </summary>
        public void Panel(float x0, float y0, float z0, float x1, float y1, float z1, uint col, (float U0, float V0, float U1, float V1, uint Col)[] inlays, (float X0, float Y0, float X1, float Y1)? window)
        {
            const float Rim = 0.05f; // the window's frame, round its own edge
            Coat = true;
            Part box = Box(x0, y0, z0, x1, y1, z1, col);
            Coat = false;
            void Flat(uint? paint, Dir facing, params Vector3[] at)
            {
                Polygon piece = Relief.Flat(at, facing.Normal());
                if (paint is uint p) Add(new List<Polygon> { piece }, p, false, detail: true);
                else box.Polygons.Add(piece);
            }
            foreach (string face in new[] { "+z", "-z" })
            {
                Dir d = FaceDir(face);
                box.Polygons.RemoveAll(p => Vector3.Dot(p.Normal, d.Normal()) > 0.999f);
                var laid = inlays.Select(i => face == "+z" ? (X0: i.U0, X1: i.U1, i.V0, i.V1, i.Col) : (X0: W - i.U1, X1: W - i.U0, i.V0, i.V1, i.Col)).ToList();
                if (window is { } r) laid.Add((r.X0 - Rim, r.X1 + Rim, r.Y0 - Rim, r.Y1 + Rim, DP));
                if (window is { } o) laid.Add((o.X0, o.X1, o.Y0, o.Y1, LidGlass)); // (the opening: no face)
                static float[] Lines(IEnumerable<float> at, float lo, float hi) => at.Select(a => Math.Clamp(a, lo, hi)).Append(lo).Append(hi).Order().Aggregate(new List<float>(), (l, a) => { if (l.Count == 0 || a - l[^1] > 1e-4f) l.Add(a); return l; }).ToArray();
                float[] xs = Lines(laid.SelectMany(i => new[] { i.X0, i.X1 }), x0, x1), ys = Lines(laid.SelectMany(i => new[] { i.V0, i.V1 }), y0, y1);
                float z = face == "+z" ? z1 : z0;
                for (int a = 0; a + 1 < xs.Length; a++)
                    for (int b = 0; b + 1 < ys.Length; b++)
                    {
                        float x = (xs[a] + xs[a + 1]) / 2, y = (ys[b] + ys[b + 1]) / 2;
                        int on = laid.FindLastIndex(i => x > i.X0 && x < i.X1 && y > i.V0 && y < i.V1);
                        if (on >= 0 && laid[on].Col == LidGlass) continue;
                        Flat(on < 0 ? null : laid[on].Col, d, Point(xs[a], ys[b], z), Point(xs[a + 1], ys[b], z), Point(xs[a + 1], ys[b + 1], z), Point(xs[a], ys[b + 1], z));
                    }
            }
            if (window is not { } w) return;
            // The opening's four sides, facing into it, and its one sheet at their middle.
            foreach (var (facing, ax, ay, bx, by) in new[] { ("+x", w.X0, w.Y0, w.X0, w.Y1), ("-x", w.X1, w.Y0, w.X1, w.Y1), ("+y", w.X0, w.Y0, w.X1, w.Y0), ("-y", w.X0, w.Y1, w.X1, w.Y1) })
                Flat(DP, FaceDir(facing), Point(ax, ay, z0), Point(bx, by, z0), Point(bx, by, z1), Point(ax, ay, z1));
            float mid = (z0 + z1) / 2;
            Box(w.X0, w.Y0, mid - 0.01f, w.X1, w.Y1, mid + 0.01f, LidGlass);
        }

        /// <summary>A whole body of plain steel, the box's size, with hollows cut in it.</summary>
        public Rec[] Body(params Hollow[] hollows) => HBox(0, 0, 0, W, H, D, ST, hollows);

        /// <summary>
        /// A round piece along an axis (0 x, 1 y, 2 z) centred at (c0, c1) on the other two, radius r0 at t0 to r1 at t1. It stays
        /// round on any size: its radius scales by the smaller of the two cross factors. A piece that runs (a shaft, barrel, drum,
        /// tank, mast, bore: the default) stretches along its axis with the block; one that keeps its proportions (a dish, lens,
        /// ball, ring, bearing) names <paramref name="keep"/>, where along the axis it is anchored, and scales whole by the
        /// smallest factor about that anchor.
        /// </summary>
        public Part Frustum(int axis, float c0, float c1, float r0, float r1, float t0, float t1, uint col, int n = 24, uint? glowCap = null, bool caps = true, bool glow = false, float pulse = 0f, float? keep = null, bool runsOn = false)
        {
            Vector3 scale = RoundScale(axis, keep);
            Vector3 Box(float t, float a, float b) => Round(axis, c0, c1, t, a, b, keep);
            var points = new List<Vector3>();
            for (int i = 0; i < n; i++)
            {
                float a = MathF.Tau * i / n;
                if (r0 > 1e-5f || i == 0) points.Add(Box(t0, r0 * MathF.Cos(a), r0 * MathF.Sin(a)));
                if (r1 > 1e-5f || i == 0) points.Add(Box(t1, r1 * MathF.Cos(a), r1 * MathF.Sin(a)));
            }
            List<Polygon> polygons = Geometry.ConvexHull(points);
            Vector3 along = Axis(axis), start = Box(t0, 0, 0);
            float end1 = Vector3.Dot(Box(t1, 0, 0) - start, along);
            bool Cap(Polygon p, float end) => p.Points.All(q => MathF.Abs(Vector3.Dot(q - start, along) - end) < 1e-4f);
            // Smooth round the side: each point's normal is the cone's, worked at the true size and carried into the box.
            Vector3 axisSheet = Geometry.Set(Vector3.Zero, axis, 1), startTrue = ToTrue(start);
            float length = (t1 - t0) * Geometry.Get(scale, axis), flare = (r1 - r0) * Geometry.Get(scale, (axis + 1) % 3);
            foreach (Polygon p in polygons)
                if (!Cap(p, 0) && !Cap(p, end1))
                    p.Normals = p.Points.Select(q =>
                    {
                        Vector3 radial = ToTrue(q) - startTrue;
                        radial -= axisSheet * Vector3.Dot(radial, axisSheet);
                        if (radial.LengthSquared() < 1e-10f) return p.Normal;
                        return TrueNormal(Vector3.Normalize(Vector3.Normalize(radial) * MathF.Abs(length) - axisSheet * flare * MathF.Sign(length)));
                    }).ToArray();
            var capAt1 = polygons.Where(p => Cap(p, end1)).ToList();
            if (!caps) polygons.RemoveAll(p => Cap(p, 0) || Cap(p, end1));
            else if (glowCap != null || runsOn) polygons.RemoveAll(capAt1.Contains); // (running on into the next piece, a barrel into its brake, it has no end of its own)
            Part part = Add(polygons, col, glow, pulse);
            if (caps && glowCap is uint gc && capAt1.Count > 0) Add(capAt1, gc, true, pulse, detail: true).Mount = null;
            return part;
        }

        /// <summary>
        /// A curved band of a round piece's side along an axis (see <see cref="Frustum"/>), radius r from t0 to t1, from angle a0 to a1
        /// (radians, from the first cross axis toward the second), in n flat steps facing out: a door of glass round a tube.
        /// </summary>
        public Part Band(int axis, float c0, float c1, float r, float t0, float t1, float a0, float a1, uint col, int n)
        {
            var polygons = new List<Polygon>();
            Vector3 At(float t, float a) => Round(axis, c0, c1, t, r * MathF.Cos(a), r * MathF.Sin(a));
            for (int i = 0; i < n; i++)
            {
                float u = a0 + (a1 - a0) * i / n, w = a0 + (a1 - a0) * (i + 1) / n, m = (u + w) / 2;
                polygons.Add(Relief.Flat(new[] { At(t0, u), At(t0, w), At(t1, w), At(t1, u) }, At(t0, m) - Round(axis, c0, c1, t0, 0, 0)));
            }
            return Add(polygons, col, false);
        }

        /// <summary>How a round piece along an axis scales (see <see cref="Frustum"/>): its cross axes by the smaller factor, its own with the block unless it keeps its proportions.</summary>
        Vector3 RoundScale(int axis, float? keep)
        {
            float cross = MathF.Min(Geometry.Get(_k, (axis + 1) % 3), Geometry.Get(_k, (axis + 2) % 3));
            return keep == null ? Geometry.Set(new Vector3(cross), axis, Geometry.Get(_k, axis)) : new Vector3(MathF.Min(cross, Geometry.Get(_k, axis)));
        }

        /// <summary>A point of a round piece along an axis centred at (c0, c1), t along it and (a, b) across it, in box units: round on any size.</summary>
        Vector3 Round(int axis, float c0, float c1, float t, float a, float b, float? keep = null)
        {
            Vector3 At(float tt, float aa, float bb) => axis switch { 0 => new Vector3(tt, c0 + aa, c1 + bb), 1 => new Vector3(c0 + aa, tt, c1 + bb), _ => new Vector3(c0 + aa, c1 + bb, tt) };
            Vector3 anchor = At(keep ?? 0, 0, 0), p = anchor + (At(t, a, b) - anchor) * RoundScale(axis, keep) / _k;
            return Point(p.X, p.Y, p.Z);
        }

        /// <summary>
        /// A barrel's bore: the open end of a round piece along the axis that stops short of its end (<c>runsOn</c>) at
        /// <paramref name="mouth"/>, facing up the axis: its end face a ring from the bore's radius <paramref name="r"/> out to its own
        /// <paramref name="rim"/> in its colour, a dark tube <paramref name="depth"/> back into it, and its bottom (lit, a plasma charge's
        /// glow). Drawn in <paramref name="n"/> steps, the piece's own, so the ring meets its rim corner to corner (nothing is cut, no
        /// sliver, no z-fighting); round on any size, inside the piece; it seals nothing. Nothing may cross it: a barrel runs on into its
        /// brake, and a ring round the barrels stands behind it. Its tube names the mouth (<see cref="Part.Mouth"/>), where a round leaves.
        /// </summary>
        public void Bore(int axis, float c0, float c1, float r, float rim, uint rimCol, float mouth, float depth, int n, uint? glow = null)
        {
            Vector3 along = Axis(axis);
            Vector3[] Ring(float radius, float t) => Enumerable.Range(0, n).Select(i => Round(axis, c0, c1, t, radius * MathF.Cos(MathF.Tau * i / n), radius * MathF.Sin(MathF.Tau * i / n))).ToArray();
            Vector3[] lip = Ring(r, mouth), edge = Ring(rim, mouth);
            var (_, walls, bottom) = Relief.Cut(lip, Ring(r, mouth - depth), along); // the bore is a recess in the ring's middle
            Add(Enumerable.Range(0, n).Select(i => Relief.Flat(new[] { edge[i], edge[(i + 1) % n], lip[(i + 1) % n], lip[i] }, along)).ToList(), rimCol, false, detail: true);
            Add(walls, BOREHOLE, false, detail: true).Mouth = Round(axis, c0, c1, mouth, 0, 0);
            Add(new List<Polygon> { bottom }, glow ?? BOREHOLE, glow != null, detail: true);
        }

        /// <summary>A box point in true metres, in the sheet's axes.</summary>
        Vector3 ToTrue(Vector3 b) => (new Vector3(Vector3.Dot(b, _ex), Vector3.Dot(b, _ey), Vector3.Dot(b, _ez)) + new Vector3(0.5f)) * _true;

        /// <summary>
        /// A round outline on the last box's face, centred at (cu, cv): round on the true size, its radius scaled by the smaller
        /// of the face's two factors.
        /// </summary>
        public (float U, float V)[] Disc(string face, float cu, float cv, float r, int n = 28)
        {
            int ua = face[1] == 'z' ? 0 : face[1] == 'x' ? 2 : 0, va = face[1] == 'y' ? 2 : 1;
            float ku = Geometry.Get(_k, ua), kv = Geometry.Get(_k, va), m = MathF.Min(ku, kv);
            return Enumerable.Range(0, n).Select(i => (cu + r * m / ku * MathF.Cos(MathF.Tau * i / n), cv + r * m / kv * MathF.Sin(MathF.Tau * i / n))).ToArray();
        }

        /// <summary>A convex (y, z) outline pushed along x from x0 to x1: a wedge.</summary>
        public Part Prism((float Y, float Z)[] yz, float x0, float x1, uint col) =>
            Add(Geometry.ConvexHull(yz.SelectMany(q => new[] { Point(x0, q.Y, q.Z), Point(x1, q.Y, q.Z) }).ToList()), col, false);

        /// <summary>A shaft from t0 to t1 with wider rings (or discs) of width w starting at each of teeth; one solid run.</summary>
        public void Drum(int axis, float c0, float c1, float t0, float t1, float r, float big, float[] teeth, float w, uint col, uint tcol, int n = 14)
        {
            var edges = new List<float> { t0 };
            foreach (float t in teeth) { edges.Add(t); edges.Add(MathF.Min(t + w, t1)); }
            edges.Add(t1);
            for (int i = 0; i < edges.Count - 1; i++)
                if (edges[i + 1] - edges[i] > 1e-6f) Frustum(axis, c0, c1, i % 2 == 1 ? big : r, i % 2 == 1 ? big : r, edges[i], edges[i + 1], i % 2 == 1 ? tcol : col, n);
        }

        // ---- on faces ---------------------------------------------------------------------------------------------------

        /// <summary>A box in sheet metres whose faces take decals and relief.</summary>
        internal readonly record struct Slab(float X0, float Y0, float Z0, float X1, float Y1, float Z1);

        /// <summary>A point of the last box's face, (u, v) from the face's lower left as seen from outside, w in from it.</summary>
        Vector3 OnFace(string face, float u, float v, float w = 0f) => OnFace(_on, face, u, v, w);

        Vector3 OnFace(in Slab b, string face, float u, float v, float w) => face switch
        {
            "+z" => Point(b.X0 + u, b.Y0 + v, b.Z1 - w), "-z" => Point(b.X1 - u, b.Y0 + v, b.Z0 + w),
            "+x" => Point(b.X1 - w, b.Y0 + v, b.Z1 - u), "-x" => Point(b.X0 + w, b.Y0 + v, b.Z0 + u),
            "+y" => Point(b.X0 + u, b.Y1 - w, b.Z1 - v), _ => Point(b.X0 + u, b.Y0 + w, b.Z0 + v),
        };

        bool OnBoundary(string face) => face switch
        {
            "+z" => _on.Z1 >= D - 1e-4f, "-z" => _on.Z0 <= 1e-4f, "+x" => _on.X1 >= W - 1e-4f, "-x" => _on.X0 <= 1e-4f, "+y" => _on.Y1 >= H - 1e-4f, _ => _on.Y0 <= 1e-4f,
        };

        /// <summary>A decal on the last box's face: inlaid, its outer face exactly on the box's, cut into it by the mesher.</summary>
        public Part Decal(string face, (float U, float V)[] outline, uint col, bool glow = false)
        {
            Dir d = FaceDir(face);
            return Add(new List<Polygon> { Relief.Flat(ToCrimp(face, outline).Select(p => OnFace(face, p.U, p.V)), d.Normal()) }, col, glow, mount: OnBoundary(face) ? d : null, detail: true);
        }

        public Part Rect(string face, float u0, float v0, float u1, float v1, uint col, bool glow = false) => Decal(face, R(u0, v0, u1, v1), col, glow);

        /// <summary>
        /// A sign of the set, by its name, painted on the last box's face: its middle (u, v) from the face's lower left as seen and its
        /// width, all in true metres, <paramref name="on"/> the face's own colour (seen past its round corners). Square, upright and
        /// readable on any size and in any frame; it takes the face's light, wear and damage, is cut into it as a decal is, and glows never.
        /// </summary>
        public Part Sign(string face, string name, float u, float v, float size, uint on)
        {
            Dir d = FaceDir(face);
            var (eu, ev, _) = FaceAxes(face);
            return Signed(name, OnFace(face, u / Vector3.Dot(Vector3.Abs(eu), _k), v / Vector3.Dot(Vector3.Abs(ev), _k)), ev, d, size, on, OnBoundary(face) ? d : null);
        }

        /// <summary>A sign with its middle at a box point on a face facing <paramref name="d"/>, upright along the sheet's <paramref name="up"/>.</summary>
        Part Signed(string name, Vector3 at, Vector3 up, Dir d, float size, uint on, Dir? mount)
        {
            if (Moving is { Kind: MotionKind.Leaf }) throw new InvalidOperationException($"the sign '{name}' is on a door's leaf: the shader slides a leaf's pattern, not a picture");
            Vector3 block = Vector3.Abs(_ex * _true.X + _ey * _true.Y + _ez * _true.Z);
            var cells = new Int3((int)MathF.Round(block.X), (int)MathF.Round(block.Y), (int)MathF.Round(block.Z));
            var sign = new Sign(name, at * block, Dirs.Closest(Axes(FramedVector(up))).Normal(), d.Normal(), size);
            Part part = Add(new List<Polygon> { Relief.Flat(sign.Outline(cells), d.Normal()) }, on, false, mount: mount, detail: true);
            part.Finish = new PartFinish { Color = part.Finish.Color, Texture = part.Finish.Texture, Sign = sign };
            return part;
        }

        /// <summary>A sheet direction in the type's frame.</summary>
        Vector3 Axes(Vector3 v) => _ex * v.X + _ey * v.Y + _ez * v.Z;

        /// <summary>
        /// Tier bars, 13 by 40 cm each at the box's true size, top left of a face below <paramref name="top"/> (sheet metres): as
        /// many as the type's tier (the sheet's count where the id names none).
        /// </summary>
        public void Tier(int n, float top, string face = "+z")
        {
            int bars = _tier > 0 ? _tier : n;
            int ua = face[1] == 'z' ? 0 : face[1] == 'x' ? 2 : 0;
            float ru = 1 / Geometry.Get(_k, ua), rv = 1 / _k.Y;
            float topTrue = top / rv;
            for (int i = 0; i < bars; i++)
            {
                float u0 = 0.15f + i * 0.24f, v0 = topTrue - 0.55f;
                if (v0 < 0.02f || (u0 + 0.13f) * ru > Geometry.Get(_drawn, ua)) continue;
                Rect(face, u0 * ru, v0 * rv, (u0 + 0.13f) * ru, (topTrue - 0.15f) * rv, 0xf2f2f2);
            }
        }

        // ---- hollows ----------------------------------------------------------------------------------------------------

        /// <summary>A hollow: its face, its convex outline in the face's (u, v) metres, its depth, its walls' and back's colours.</summary>
        public sealed record Hollow(string Face, (float U, float V)[] Outline, float Depth, uint Wall, uint Back, bool Bore = false);

        /// <summary>
        /// A box with hollows cut in: a solid body (it collides and seals: a hollow is a dead end), each hollow a recess
        /// (<see cref="Recess"/>); what is drawn inside a hollow (<see cref="Layer"/> below 0) sits in the last.
        /// </summary>
        public Rec[] HBox(float x0, float y0, float z0, float x1, float y1, float z1, uint col, params Hollow[] hollows)
        {
            Box(x0, y0, z0, x1, y1, z1, col);
            return hollows.Select(h => { Rec made = Recess(h); _hollow = FaceDir(h.Face); return made; }).ToArray();
        }

        /// <summary>A recess into the last box's face, what stands in it drawn in the mouth's own (u, v) sheet metres (<see cref="Rec"/>).</summary>
        public Rec Recess(Hollow h) => new(this, h, default);

        /// <summary>
        /// The one way a look's front has a display (owner, 12 Dec: "Screens are set into a face"; 15 Dec, on lit bars standing in wells:
        /// "Aren't these displays?"): a dark pane a few millimetres into the last box's front, a rim round it, to inlay its readout on in
        /// sheet metres. Its depth and rim are true ones at any size.
        /// </summary>
        public Rec Display(float u0, float v0, float u1, float v1)
        {
            const uint Rim = 0x3d405b, Glass = 0x0b1320;
            float x = TrueX(0.015f), y = TrueY(0.015f);
            Rect("+z", u0 - x, v0 - y, u1 + x, v1 + y, Rim);
            return Recess(new Hollow("+z", R(u0, v0, u1, v1), DeviceDetail.PaneDepth / _k.Z, Rim, Glass));
        }

        /// <summary>How far relief stops short of its face (unset, a piece stands this far in), in its recess's units, so nothing of it lies in the face's plane.</summary>
        public const float StandOff = 0.012f;

        /// <summary>A rim standing <paramref name="high"/> out of the last box's face (sheet metres), between two outlines of as many points each: a seat on its pan.</summary>
        public Part Rim(string face, (float U, float V)[] inner, (float U, float V)[] outer, float high, uint col)
        {
            (Vector3[], Vector3[]) At((float U, float V)[] at) => (at.Select(p => OnFace(face, p.U, p.V)).ToArray(), at.Select(p => OnFace(face, p.U, p.V, -high)).ToArray());
            return Add(Relief.Ring(At(inner), At(outer), FaceDir(face).Normal()), col, false, detail: true);
        }

        /// <summary>Glass set flush in a hollow's mouth on the last box's face.</summary>
        public void Pane(string face, (float U, float V)[] outline)
        {
            Dir d = FaceDir(face);
            Add(new List<Polygon> { Relief.Flat(outline.Select(p => OnFace(face, p.U, p.V)), d.Normal()) }, Glazing, false, mount: d, detail: true);
        }
    }
}

/// <summary>
/// How a moving piece of a device moves: turning about an axis, sliding to and fro, a glow pulsing, aimed by its block (a
/// turret's head yaws; its barrels pitch, then yaw with the head), or a door's leaf sliding into its frame.
/// </summary>
public enum MotionKind : byte { Spin, Slide, Pulse, Yaw, Pitch, Leaf, Lid }

/// <summary>
/// A piece's motion, in its block's box units: a spin about <see cref="Axis"/> through <see cref="Pivot"/> at <see cref="Rate"/>
/// radians a second; a slide of <see cref="Axis"/> each way, <see cref="Rate"/> radians a second round its cycle, from
/// <see cref="Phase"/>; a glow's pulse at <see cref="Rate"/>; aimed, a yaw about <see cref="Axis"/> (its block's up) through
/// <see cref="Pivot"/>, or a pitch about <see cref="Axis"/> through <see cref="Pivot"/> (on the yaw's axis) from its least turn
/// <see cref="Phase"/> to its most <see cref="Rate"/>, radians, then the yaw; a spin or slide may ride an aimed piece
/// (<see cref="Rides"/>), turned by the aim after its own motion; a leaf, slid by <see cref="Axis"/> when its door stands wide open,
/// whatever is past the plane across that way through <see cref="Pivot"/> cut away; a lid, as far as it stands open, swung a quarter turn out
/// about the block axis <see cref="Phase"/> names (<see cref="Lid"/>) through its hinge <see cref="Pivot"/>, then slid by <see cref="Axis"/>. The mesher hands it to the shader: nothing is remeshed as it moves.
/// </summary>
public readonly record struct PartMotion(MotionKind Kind, Vector3 Pivot, Vector3 Axis, float Rate, float Phase)
{
    /// <summary>Moved by its own block's state (its spin, its aim, how far open it stands), not the shared clock: drawn as an instance of its block's own.</summary>
    public bool Own => Spool != null || Kind is MotionKind.Yaw or MotionKind.Pitch or MotionKind.Leaf or MotionKind.Lid || Rides != null;

    /// <summary>The aimed piece it rides, <see cref="MotionKind.Yaw"/> (the head) or <see cref="MotionKind.Pitch"/> (the barrels), if any: a minigun's rotary spins on its barrels.</summary>
    public MotionKind? Rides { get; init; }

    /// <summary>How its block's aim turns it: 0 not at all, 1 by its yaw, 2 by its pitch and then its yaw.</summary>
    public int AimedBy => Kind == MotionKind.Pitch || Rides == MotionKind.Pitch ? 2 : Kind == MotionKind.Yaw || Rides == MotionKind.Yaw ? 1 : 0;

    /// <summary>
    /// Set: it moves only while its block's spin input is held, spinning up and down (<see cref="Structures.Spool"/>), on its block's
    /// own clock (<see cref="Spooling.Clock"/>) in place of the shader's. Every look's spins and slides have one (<see cref="Looks.Make"/>).
    /// </summary>
    public Spool? Spool { get; init; }

    /// <summary>A spin; a negative rate turns the other way, kept as the axis reversed (the shader reads a negative rate as a slide).</summary>
    public static PartMotion Spin(Vector3 pivot, Vector3 axis, float rate) => new(MotionKind.Spin, pivot, Vector3.Normalize(axis) * MathF.Sign(rate), MathF.Abs(rate), 0f);
    public static PartMotion Slide(Vector3 reach, float rate, float phase) => new(MotionKind.Slide, Vector3.Zero, reach, rate, phase);
    public static PartMotion Pulse(float rate) => new(MotionKind.Pulse, Vector3.Zero, Vector3.Zero, rate, 0f);
    /// <summary>Half a door's leaf: it slides by <paramref name="reach"/> into the jamb that stands across its way at <paramref name="jamb"/>.</summary>
    public static PartMotion Leaf(Vector3 jamb, Vector3 reach) => new(MotionKind.Leaf, jamb, reach, 0f, 0f);
    /// <summary>
    /// A lid that swings out and slides round (a cryopod's): a quarter turn about <paramref name="up"/> through its <paramref name="hinge"/>,
    /// then a slide by <paramref name="slide"/>, both by how far open its block stands, so it lies drawn and never jumps. Its up is one of
    /// the box's six axes, kept as its index (+x, -x, +y, -y, +z, -z) in place of a phase.
    /// </summary>
    public static PartMotion Lid(Vector3 hinge, Vector3 up, Vector3 slide) => new(MotionKind.Lid, hinge, slide, 0f, AxisIndex(up));

    /// <summary>The nearest of a box's six axes to a direction, as its index: +x, -x, +y, -y, +z, -z.</summary>
    public static int AxisIndex(Vector3 v)
    {
        Vector3 a = Vector3.Abs(v);
        int k = a.X >= a.Y && a.X >= a.Z ? 0 : a.Y >= a.Z ? 1 : 2;
        float s = k == 0 ? v.X : k == 1 ? v.Y : v.Z;
        return k * 2 + (s < 0 ? 1 : 0);
    }

    /// <summary>The box axis an index names (<see cref="AxisIndex"/>).</summary>
    public static Vector3 AxisOf(int k) => (k >> 1) switch { 0 => Vector3.UnitX, 1 => Vector3.UnitY, _ => Vector3.UnitZ } * ((k & 1) == 0 ? 1f : -1f);

    public static PartMotion Yaw(Vector3 pivot, Vector3 up) => new(MotionKind.Yaw, pivot, Vector3.Normalize(up), 0f, 0f);
    /// <summary>A pitch about <paramref name="axis"/> (positive raises the front when it is the block's left), from <paramref name="least"/> to <paramref name="most"/> radians.</summary>
    public static PartMotion Pitch(Vector3 pivot, Vector3 axis, float least, float most) => new(MotionKind.Pitch, pivot, Vector3.Normalize(axis), most, least);

    /// <summary>Where a point of the piece is at time <paramref name="t"/> (seconds), as the shader moves it.</summary>
    public Vector3 At(Vector3 p, float t)
    {
        switch (Kind)
        {
            case MotionKind.Spin:
                return Pivot + Vector3.Transform(p - Pivot, Quaternion.CreateFromAxisAngle(Axis, Rate * t));
            case MotionKind.Slide:
                return p + Axis * MathF.Sin(Rate * t + Phase);
            default:
                return p;
        }
    }
}

/// <summary>
/// How a part's moving pieces spin up and down (owner, 12 Dec: "They'd spin up and spin down", "like the gattling gun woudl"): from
/// still to full speed over <see cref="Up"/> seconds while its spin input is held, back to still over <see cref="Down"/> once let go.
/// Any look may name one (a drill's bits, a harvester's drums, a gun's barrels).
/// </summary>
/// <param name="Worked">Run by whoever works it (a trigger, a send), and heard; else it runs by itself while its device works (owner, 17 Dec:
/// "the animated bit in devices need not animate when broken or unpowered").</param>
public readonly record struct Spool(float Up, float Down, bool Worked = true);

/// <summary>
/// A placed part's spin input and where its spin has got to: its speed (0 still to 1 full) ramps toward the input, and its clock, the
/// seconds it has turned at full speed, runs with it. The shader turns its pieces by the clock, so a change of speed never jumps them.
/// </summary>
public sealed class Spooling
{
    public readonly Spool Spool;
    /// <summary>Held: spin up to full; let go: spin down to still.</summary>
    public bool Input;
    public float Speed;
    public double Clock;

    public Spooling(Spool spool) => Spool = spool;

    public void Tick(float dt)
    {
        Speed = Input ? MathF.Min(1f, Speed + dt / MathF.Max(1e-3f, Spool.Up)) : MathF.Max(0f, Speed - dt / MathF.Max(1e-3f, Spool.Down));
        Clock += Speed * dt;
    }

    /// <summary>A look's spool: the first its moving pieces name (null: none spins up).</summary>
    public static Spool? Of(BlockType look)
    {
        if (!look.Spools.Known) look.Spools = (true, look.Parts.Concat(look.Detail).Select(p => p.Motion?.Spool).FirstOrDefault(sp => sp != null));
        return look.Spools.Spool;
    }
}

/// <summary>A look's bores (<see cref="Part.Mouth"/>): where the rounds of a gun that fires them leave.</summary>
public static class Bores
{
    public static List<Part> Of(BlockType look) =>
        look.Parts.Concat(look.Detail).SelectMany(p => p.Pieces ?? (IEnumerable<Part>)new[] { p }).Where(p => p.Mouth != null).ToList();

    /// <summary>
    /// Where its <paramref name="k"/>th shot leaves (its bores in turn), box units, and a point behind it on its line, as its block's aim
    /// has them (a turret's yaw and pitch); with no bore (a beam), the middle of its front face and its block's middle.
    /// </summary>
    public static (Vector3 Mouth, Vector3 Behind) Muzzle(BlockType look, int k, float yaw = 0f, float pitch = 0f)
    {
        Vector3 front = (look.Front ?? Dir.NegZ).Normal();
        List<Part> bores = Of(look);
        if (bores.Count == 0) return (front * 0.6f, Vector3.Zero);
        Part p = bores[k % bores.Count];
        Vector3 size = look.Size.ToVector3(), q = p.Mouth.Value * size, back = q - front * size;
        if (p.Motion is { AimedBy: > 0 } m && Aiming.Of(look) is Aiming aim) (q, back) = (aim.Turn(m, q, size, yaw, pitch), aim.Turn(m, back, size, yaw, pitch));
        return (q / size, back / size);
    }
}

/// <summary>
/// A look that aims (a turret): its head's yaw and its barrels' pitch, as its pieces name them; the pitch's least and most turn
/// bound its aim, and a block switched off parks its barrels at the least.
/// </summary>
public readonly record struct Aiming(PartMotion Yaw, PartMotion Pitch)
{
    public float Least => Pitch.Phase;
    public float Most => Pitch.Rate;

    /// <summary>
    /// A point of a piece turned by its block's aim, as the shader turns it (<see cref="PartMotion.AimedBy"/>): about the barrels' axis
    /// by the pitch, then about the head's by the yaw, both through the pitch's pivot (it lies on the yaw's axis); <paramref name="size"/>
    /// scales box units to the block's own metres.
    /// </summary>
    public Vector3 Turn(PartMotion m, Vector3 p, Vector3 size, float yaw, float pitch)
    {
        Vector3 o = Pitch.Pivot * size;
        if (m.AimedBy == 2) p = o + Vector3.Transform(p - o, Quaternion.CreateFromAxisAngle(Pitch.Axis, pitch));
        return m.AimedBy == 0 ? p : o + Vector3.Transform(p - o, Quaternion.CreateFromAxisAngle(Yaw.Axis, yaw));
    }

    /// <summary>A look's aim, or null if nothing of it aims.</summary>
    public static Aiming? Of(BlockType look)
    {
        PartMotion? yaw = null, pitch = null;
        foreach (Part p in look.Parts.Concat(look.Detail))
            if (p.Motion is { Kind: MotionKind.Yaw } y) yaw = y;
            else if (p.Motion is { Kind: MotionKind.Pitch } q) pitch = q;
        return yaw is PartMotion a && pitch is PartMotion b ? new Aiming(a, b) : null;
    }
}
