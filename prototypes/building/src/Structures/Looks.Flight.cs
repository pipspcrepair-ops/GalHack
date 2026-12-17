using System;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// What turns, lifts and sets a craft down: gyros and hover plates, one look per tier (owner, 17 Dec), and the landing gear, its three
/// sizes one look. Each told from any side (<see cref="Sheet.Face"/>); T1's gyro, T2's hover plate and the gear as on the owner's approved sheets.
/// </summary>
public static partial class Looks
{
    // ==================================================================== gyros
    /// <summary>T1: a closed box, its flywheel seen in a slot or a port on each side. Its drawing's front is its top as it stands.</summary>
    static void GyroA(Sheet s, float W, float H, float D)
    {
        s.Body(); s.Tier(1, H);
        Sheet.Side At(string face, string shows) => s.Face(face, shows).At(0, 0, s.TrueW / 2);
        const float c = 1.24f, e = 1; // beside its tier bar
        At("+z", "flywheel in its gimbal ring").Hole(c, e, 0.63f, 0.28f).Ring(c, e, 0.48f, 0.58f, 0.2f, MID).Pad(c - 0.5f, e - 0.06f, c - 0.34f, e + 0.06f, 0.15f, LT).Pad(c + 0.34f, e - 0.06f, c + 0.5f, e + 0.06f, 0.15f, LT)
            .Disc(c, e, 0.37f, 0.09f).Ring(c, e, 0.28f, 0.38f, 0.17f, LT).Disc(c, e, 0.11f, 0.22f, ORN);
        At("-z", "the wheel's spokes, axle bearing").Hole(1, 1, 0.72f, 0.28f).Ring(1, 1, 0.5f, 0.66f, 0.19f, LT).Spokes(1, 1, 0.14f, 0.52f, 5, 0.16f, 0.1f, 0.12f, MathF.PI / 2, MID).Disc(1, 1, 0.2f, 0.22f).Disc(1, 1, 0.09f, 0.26f, LT, 6);
        Sheet.Rec rim = At("-x", "the wheel's rim in its bearings").Cut(0.42f, 0.25f, 1.58f, 1.75f, 0.28f)
            .Turned(true, 1, 1, LT, 72, (0.82f, 0.96f), (1.18f, 0.96f)).Turned(true, 1, 1, DK, 72, (0.74f, 0.9f), (0.82f, 0.9f)).Turned(true, 1, 1, DK, 72, (1.18f, 0.9f), (1.26f, 0.9f))
            .Pad(0.48f, 0.76f, 0.66f, 1.24f, 0.2f, MID).Pad(1.34f, 0.76f, 1.52f, 1.24f, 0.2f, MID);
        foreach (float u in new[] { 0.57f, 1.43f }) foreach (float v in new[] { 0.86f, 1.14f }) rim.Disc(u, v, 0.04f, 0.23f, LT, 6);
        At("+x", "the gimbal's pivot and yoke").Hole(1, 1, 0.66f, 0.2f).Stand(new[] { (0.86f, 0.4f), (1.14f, 0.4f), (1.3f, 1f), (1.14f, 1.6f), (0.86f, 1.6f), (0.7f, 1f) }, MID, false, 0.08f)
            .Disc(1, 1, 0.24f, 0.13f).Disc(1, 1, 0.13f, 0.18f, ORN).Disc(1, 0.5f, 0.05f, 0.11f, LT, 6).Disc(1, 1.5f, 0.05f, 0.11f, LT, 6);
        var slot = At("+y", "the rim in its slot, the motor under it");
        slot.Cut(0.4f, 0.72f, 1.6f, 1.28f, 0.2f).Turned(false, 1, 1, LT, 72, (0.84f, 0.95f), (1.16f, 0.95f));
        slot.Cut(0.6f, 1.42f, 1.4f, 1.8f, 0.2f).Rod(true, 1.61f, 0.17f, 0.13f, 0.68f, 1.2f).Pad(1.2f, 1.49f, 1.32f, 1.73f, 0.16f).Pad(0.8f, 1.48f, 0.86f, 1.74f, 0.18f).Pad(0.98f, 1.48f, 1.04f, 1.74f, 0.18f);
        Sheet.Rec brake = At("-y", "the wheel's brake disc, caliper").Hole(1, 1, 0.76f, 0.17f).Ring(1, 1, 0.34f, 0.62f, 0.07f, LT, 36).Disc(1, 1, 0.26f, 0.12f).Disc(1, 1, 0.1f, 0.15f, LT, 6).Bolts(1, 1, 0.18f, 5, 0.03f, 0.145f, -MathF.PI / 2);
        brake.Stand(new[] { (0.66f, 1.36f), (0.8f, 1.22f), (1.2f, 1.22f), (1.34f, 1.36f), (1.26f, 1.67f), (0.74f, 1.67f) }, MID, false, 0.15f);
    }

    /// <summary>T2: a spoked flywheel turning in an open well, facing out (owner, 13 Dec: "rotate the gyro so it's hollow faces outwards"), in true metres.</summary>
    static void GyroB(Sheet s, float W, float H, float D)
    {
        s.Body(); s.Tier(2, H);
        const float v = 0.9f;
        Sheet.Rec well = s.Face("+z", "its flywheel, under a yoke").Hole(1, v, 0.7f, 0.8f, DP, 40);
        s.Moving = PartMotion.Spin(s.Point(1, v, D), s.Axis(2), 3f);
        well.Ring(1, v, 0.42f, 0.62f, 0.42f, LT, 40).Spokes(1, v, 0.13f, 0.45f, 6, 0.1f, 0.13f, 0.3f, MathF.PI / 6, MID).Disc(1, v, 0.18f, 0.46f);
        s.Moving = null;
        foreach (float a in new[] { 0.25f, 1.25f }) well.Gem(MID, Ray(1, v, a * MathF.PI, 0.1f, 0.7f, 0.07f, 0.1f, 0.22f));
        well.Gem(ORN, Wheel(1, v, 0.16f, 0.04f, 0.28f, 12));

        // Back: the motor that turns it, finned, lying across.
        s.Face("-z", "its motor, finned").Cut(0.3f, 0.4f, 1.7f, 1.6f, 0.32f).Finned(true, 0.95f, 0.32f, 0.22f, 0.29f, 0.5f, 1.3f, 8, 0.045f).Rod(true, 0.95f, 0.32f, 0.25f, 1.3f, 1.42f, DK).Rod(true, 0.95f, 0.32f, 0.09f, 1.42f, 1.7f, LT)
            .Pad(0.6f, 0.4f, 0.75f, 0.75f, 0.2f).Pad(1.1f, 0.4f, 1.25f, 0.75f, 0.2f).Pad(0.7f, 1.2f, 1.1f, 1.5f, 0.24f);
        // Left: the rim edge on, its two brake shoes.
        s.Face("-x", "the wheel's rim, two brake shoes").Cut(0.55f, 0.2f, 1.45f, 1.6f, 0.2f).Turned(true, v, 0.95f, LT, 72, (0.84f, 0.87f), (1.16f, 0.87f)).Pad(0.75f, 0.2f, 1.25f, 0.49f, 0.15f, ORN).Pad(0.75f, 1.31f, 1.25f, 1.6f, 0.15f, ORN);
        // Right: the servo's wheels that tilt it.
        s.Face("+x", "the servo's gears").Cut(0.25f, 0.4f, 1.75f, 1.6f, 0.2f).Gear(0.8f, 1, 0.42f, 0.05f, 24, 0.1f).Disc(0.8f, 1, 0.16f, 0.15f).Disc(0.8f, 1, 0.07f, 0.18f, LT, 6).Gear(1.42f, 1, 0.16f, 0.045f, 10, 0.12f, 0.31f, LT).Disc(1.42f, 1, 0.07f, 0.17f, ORN);
        // Top: two springs that steady it.
        Sheet.Rec top = s.Face("+y", "two springs that steady it").Cut(0.3f, 0.35f, 1.7f, 1.65f, 0.28f);
        foreach (float k in new[] { 0.7f, 1.3f }) top.Finned(true, k, 0.21f, 0.08f, 0.15f, 0.5f, 1.5f, 8, 0.06f, LT).Pad(0.3f, k - 0.14f, 0.5f, k + 0.14f, 0.2f).Pad(1.5f, k - 0.14f, 1.7f, k + 0.14f, 0.2f);
        // Bottom: its four mounts.
        var foot = s.Face("-y", "four mounts, bolted");
        foreach (float u in new[] { 0.5f, 1.5f }) foreach (float w in new[] { 0.5f, 1.5f }) foot.Hole(u, w, 0.32f, 0.14f).Disc(u, w, 0.22f, 0.07f, MID).Disc(u, w, 0.09f, 0.12f, LT, 6);
    }

    /// <summary>A disc standing on nothing but what it meets: a cylinder of hull points, w0 to w1 in from the face.</summary>
    static (float, float, float)[] Wheel(float u, float v, float r, float w0, float w1, int n) =>
        Enumerable.Range(0, n).SelectMany(i => new[] { (u + r * MathF.Cos(MathF.Tau * i / n), v + r * MathF.Sin(MathF.Tau * i / n), w0), (u + r * MathF.Cos(MathF.Tau * i / n), v + r * MathF.Sin(MathF.Tau * i / n), w1) }).ToArray();

    /// <summary>T3: a ball spinning in three rings, each hung in the one round it on two pins, in true metres.</summary>
    static void GyroD(Sheet s, float W, float H, float D)
    {
        s.Body(); s.Tier(3, H); s.Warn(W - 0.15f, H - 0.35f, 0.4f);
        const float u = 1.5f, v = 1.45f, w = 0.74f;
        Sheet.Rec bay = s.Face("+z", "a ball spinning in three rings").Hole(u, v, 1.15f, 1.45f, DP, 48);
        var still = Matrix4x4.Identity;
        var middle = Matrix4x4.CreateRotationY(0.42f);            // hung top and bottom
        var inner = Matrix4x4.CreateRotationX(0.6f) * middle;     // hung left and right, in the middle one
        (float, float, float) In(Matrix4x4 turn, float x, float y, float z) { var p = Vector3.Transform(new Vector3(x, y, z), turn); return (u + p.X, v + p.Y, w + p.Z); }
        void Hoop(Matrix4x4 turn, float r0, float r1, float half, uint col, int n = 24)
        {
            for (int i = 0; i < n; i++)
                bay.Gem(col, new[] { i, i + 1 }.Select(k => MathF.Tau * k / n).SelectMany(a => new[] { r0, r1 }.SelectMany(r => new[] { -half, half }.Select(z => In(turn, r * MathF.Cos(a), r * MathF.Sin(a), z)))).ToArray());
        }
        void Pins(Matrix4x4 turn, bool upright, float r0, float r1)
        {
            foreach (float way in new[] { -1f, 1f })
                bay.Gem(ORN, new[] { r0, r1 }.SelectMany(r => new[] { -0.05f, 0.05f }.SelectMany(a => new[] { -0.05f, 0.05f }.Select(b => upright ? In(turn, a, way * r, b) : In(turn, way * r, a, b)))).ToArray());
        }
        Hoop(still, 0.93f, 1.04f, 0.08f, MID); Pins(still, false, 1f, 1.14f);
        Hoop(middle, 0.75f, 0.85f, 0.07f, LT); Pins(middle, true, 0.81f, 0.96f);
        Hoop(inner, 0.57f, 0.66f, 0.06f, DK); Pins(inner, false, 0.62f, 0.78f);
        // The ball, turning about the pins that hold it in the inner ring, six weights round it.
        Pins(inner, true, 0.38f, 0.6f);
        Vector3 axle = Vector3.Transform(Vector3.UnitY, inner);
        s.Moving = PartMotion.Spin(s.Point(u, v, D - w), Vector3.Normalize(s.Vector(axle.X, axle.Y, -axle.Z)), 4f);
        const int round = 16, bands = 8;
        bay.Gem(LT, Enumerable.Range(1, bands - 1).SelectMany(j => Enumerable.Range(0, round).Select(i =>
        {
            float up = MathF.PI * j / bands - MathF.PI / 2, a = MathF.Tau * i / round, r = 0.44f * MathF.Cos(up);
            return In(inner, r * MathF.Cos(a), 0.44f * MathF.Sin(up), r * MathF.Sin(a));
        })).Append(In(inner, 0, 0.44f, 0)).Append(In(inner, 0, -0.44f, 0)).ToArray());
        for (int i = 0; i < 6; i++)
        {
            float a = MathF.Tau * i / 6;
            bay.Gem(ORN, new[] { 0.38f, 0.5f }.SelectMany(r => new[] { -0.14f, 0.14f }.SelectMany(da => new[] { -0.08f, 0.08f }.Select(y => In(inner, r * MathF.Cos(a + da), y, r * MathF.Sin(a + da))))).ToArray());
        }
        s.Moving = null;

        // Back: the drive, a great wheel and the motor's pinion.
        s.Face("-z", "its drive, a great gear and pinion").Cut(0.35f, 0.45f, 2.65f, 2.55f, 0.35f).Gear(1.3f, 1.5f, 0.82f, 0.08f, 32, 0.14f).Ring(1.3f, 1.5f, 0.42f, 0.6f, 0.2f).Disc(1.3f, 1.5f, 0.24f, 0.26f, LT).Disc(1.3f, 1.5f, 0.1f, 0.32f, ORN, 6)
            .Gear(2.28f, 1.5f, 0.16f, 0.07f, 8, 0.2f, 0.39f, LT).Disc(2.28f, 1.5f, 0.07f, 0.28f, DK);
        // Left: the outer ring's bearing.
        s.Face("-x", "the outer ring's bearing").Hole(1.5f, 1.5f, 1.15f, 0.3f, HB, 40).Disc(1.5f, 1.5f, 0.95f, 0.08f, MID, 40).Bolts(1.5f, 1.5f, 0.8f, 12, 0.06f, 0.13f).Ring(1.5f, 1.5f, 0.42f, 0.62f, 0.2f, LT).Disc(1.5f, 1.5f, 0.3f, 0.25f).Disc(1.5f, 1.5f, 0.12f, 0.28f, ORN, 6);
        // Right: four coils that push on it.
        Sheet.Rec coils = s.Face("+x", "four coils that turn it").Cut(0.4f, 0.4f, 2.6f, 2.6f, 0.3f);
        foreach (float c in new[] { 0.95f, 2.05f })
            foreach (var (t0, t1) in new[] { (0.6f, 1.36f), (1.64f, 2.4f) })
                coils.Finned(false, c, 0.3f, 0.17f, 0.27f, t0, t1, 6, 0.07f, MID).Pad(c - 0.2f, t0 < 1 ? 0.4f : 2.4f, c + 0.2f, t0 < 1 ? 0.6f : 2.6f, 0.2f);
        coils.Pad(0.4f, 1.36f, 2.6f, 1.64f, 0.14f, LT).Disc(1.5f, 1.5f, 0.2f, 0.2f).Disc(1.5f, 1.5f, 0.09f, 0.26f, ORN, 6);
        // Top: the cables into it, through a slip ring.
        Sheet.Rec top = s.Face("+y", "its slip ring, three cables in").Cut(Octagon(0.4f, 0.4f, 2.6f, 2.6f, 0.5f), 0.3f);
        top.Disc(1.5f, 1.5f, 0.62f, 0.1f, MID, 32).Ring(1.5f, 1.5f, 0.36f, 0.48f, 0.18f, LT).Disc(1.5f, 1.5f, 0.22f, 0.24f);
        for (int i = 0; i < 3; i++)
        {
            float a = MathF.PI / 2 + MathF.Tau * i / 3, c = MathF.Cos(a), q = MathF.Sin(a);
            top.Bar(1.5f + 0.55f * c, 1.5f + 0.55f * q, 1.5f + 0.86f * c, 1.5f + 0.86f * q, 0.22f, 0.22f, 0.16f).Disc(1.5f + 0.86f * c, 1.5f + 0.86f * q, 0.17f, 0.22f, DK).Disc(1.5f + 0.86f * c, 1.5f + 0.86f * q, 0.08f, 0.26f, ORN);
        }
        // Bottom: the frame it stands on, braced corner to corner.
        Sheet.Rec foot = s.Face("-y", "four feet, a braced frame").Cut(0.3f, 0.3f, 2.7f, 2.7f, 0.22f);
        foot.Bar(0.7f, 0.7f, 2.3f, 2.3f, 0.2f, 0.2f, 0.1f, MID).Bar(0.7f, 2.3f, 2.3f, 0.7f, 0.2f, 0.2f, 0.07f, MID);
        foreach (float a in new[] { 0.7f, 2.3f }) foreach (float b in new[] { 0.7f, 2.3f }) foot.Disc(a, b, 0.32f, 0.14f).Disc(a, b, 0.13f, 0.19f, LT, 6);
    }

    // ==================================================================== hover plates
    const float PlateFoot = 0.45f;

    /// <summary>A hover plate's plate, filling the top (mount) face, in true metres; its top recess, for its jets' heads.</summary>
    static Sheet.Rec Plate(Sheet s, float W, float D, string jets, string heads)
    {
        s.Box(0, PlateFoot, 0, W, 1, D, 0x8b93a3); s.Tier(2, 1 - PlateFoot); s.Rect("+z", W < 1.5f ? 0.4f : 0.8f, 0.12f, W - 0.15f, 0.24f, ORN);
        s.On("+z", "its plate, the jets under it"); s.On("-y", jets);
        return s.On("+y", heads).Cut(0.14f, 0.14f, W - 0.14f, D - 0.14f, 0.26f);
    }

    /// <summary>T1: one round jet.</summary>
    static void HovB(Sheet s, float W, float H, float D)
    {
        Plate(s, W, D, "one round jet", "the jet's head, three bolts").Disc(0.5f, 0.5f, 0.34f, 0.07f).Disc(0.5f, 0.5f, 0.22f, 0.15f, MID).Disc(0.5f, 0.5f, 0.09f, 0.22f, LT).Bolts(0.5f, 0.5f, 0.28f, 3, 0.035f, 0.11f, MathF.PI / 2);
        s.On("-z", "its feed coupling").Cut(0.28f, 0.09f, 0.72f, 0.46f, 0.09f).Ring(0.5f, 0.275f, 0.07f, 0.13f, 0.07f, MID);
        s.On("-x", "cooling louvre").Cut(0.16f, 0.1f, 0.84f, 0.45f, 0.1f).Louvre(false, 0.19f, 0.1f, 0.81f, 0.45f, 5);
        s.On("+x", "valve cover, its latch").Cut(0.2f, 0.09f, 0.8f, 0.46f, 0.07f).Pad(0.25f, 0.14f, 0.75f, 0.41f, 0.03f, MID).Pad(0.44f, 0.14f, 0.56f, 0.22f, 0.055f, LT);
        s.Frustum(1, 0.5f, 0.5f, 0.3f, 0.3f, 0, 0.08f, ORN); s.Frustum(1, 0.5f, 0.5f, 0.31f, 0.44f, 0.08f, PlateFoot, DK);
    }

    /// <summary>T2: four jets, fed from one plenum.</summary>
    static void HovA(Sheet s, float W, float H, float D)
    {
        Sheet.Rec top = Plate(s, W, D, "four jets", "the jets' heads, fed from one plenum");
        foreach (float u in new[] { 0.5f, 1.5f })
            foreach (float v in new[] { 0.5f, 1.5f })
                top.Bar(u, v, 1, 1, 0.16f, 0.16f, 0.13f, MID).Disc(u, v, 0.34f, 0.09f).Disc(u, v, 0.25f, 0.17f, MID).Disc(u, v, 0.1f, 0.22f, LT);
        top.Disc(1, 1, 0.27f, 0.2f).Disc(1, 1, 0.14f, 0.24f, LT, 6);
        Sheet.Rec feed = s.On("-z", "two feed couplings").Cut(0.45f, 0.08f, 1.55f, 0.47f, 0.09f);
        foreach (float u in new[] { 0.72f, 1.28f }) feed.Ring(u, 0.275f, 0.09f, 0.15f, 0.07f, MID);
        s.On("-x", "cooling louvre").Cut(0.35f, 0.1f, 1.65f, 0.45f, 0.1f).Louvre(false, 0.39f, 0.1f, 1.61f, 0.45f, 9);
        s.On("+x", "valve cover, two latches").Cut(0.5f, 0.08f, 1.5f, 0.47f, 0.07f).Pad(0.55f, 0.13f, 1.45f, 0.42f, 0.03f, MID).Pad(0.7f, 0.13f, 0.78f, 0.24f, 0.055f, LT).Pad(1.22f, 0.13f, 1.3f, 0.24f, 0.055f, LT);
        foreach (float cx in new[] { 0.5f, 1.5f })
            foreach (float cz in new[] { 0.5f, 1.5f }) { s.Frustum(1, cx, cz, 0.19f, 0.19f, 0, 0.05f, ORN); s.Frustum(1, cx, cz, 0.18f, 0.36f, 0.05f, PlateFoot, DK); }
    }

    /// <summary>T3: three long jets, front to back, each under its own header.</summary>
    static void HovC(Sheet s, float W, float H, float D)
    {
        float[] jets = { 0.55f, 1.5f, 2.45f };
        Sheet.Rec top = Plate(s, W, D, "three long jets", "three headers, one pipe across");
        foreach (float u in jets)
        {
            top.Pad(u - 0.3f, 0.35f, u + 0.3f, 2.65f, 0.1f);
            top.Rod(false, u, 0.2f, 0.17f, 0.45f, 2.55f);
            foreach (float v in new[] { 0.75f, 2.25f }) top.Pad(u - 0.2f, v - 0.06f, u + 0.2f, v + 0.06f, 0.245f, LT);
        }
        top.Rod(true, 1.5f, 0.15f, 0.13f, 0.3f, 2.7f, LT);
        Sheet.Rec feed = s.On("-z", "a feed main, three branches").Cut(0.35f, 0.08f, 2.65f, 0.47f, 0.1f).Rod(true, 0.36f, 0.1f, 0.07f, 0.35f, 2.65f, LT);
        foreach (float u in jets) feed.Pad(u - 0.12f, 0.08f, u + 0.12f, 0.36f, 0.06f, MID);
        var fins = s.On("-x", "two banks of cooling fins");
        foreach (float u in new[] { 0.3f, 1.6f }) fins.Cut(u, 0.1f, u + 1.1f, 0.45f, 0.1f).Louvre(true, u, 0.12f, u + 1.1f, 0.43f, 3);
        Sheet.Rec valves = s.On("+x", "three valve wheels").Cut(0.4f, 0.07f, 2.6f, 0.48f, 0.1f);
        foreach (float u in new[] { 0.75f, 1.5f, 2.25f }) valves.Ring(u, 0.275f, 0.1f, 0.15f, 0.08f, ORN).Spokes(u, 0.275f, 0, 0.11f, 3, 0.035f, 0.035f, 0.055f, MathF.PI / 2, LT).Disc(u, 0.275f, 0.035f, 0.07f, LT);
        foreach (float x in jets) { s.Box(x - 0.17f, 0, 0.3f, x + 0.17f, 0.1f, 2.7f, ORN, true); s.Box(x - 0.27f, 0.1f, 0.2f, x + 0.27f, PlateFoot, 2.8f, DK); }
    }

    // ==================================================================== landing gear
    /// <summary>Landing gear, drawn at its own size: a cleated skid on the ground, struts up to a plate that fills the top (mount) face, their heads bolted in it.</summary>
    static void Gear(Sheet s, float W, float H, float D)
    {
        float[] across = W < 1.5f ? new[] { 0.5f } : new[] { 0.5f, 1.5f }, along = D < 3 ? new[] { 0.5f, 1.5f } : new[] { 0.6f, 2.0f, 3.4f };
        foreach (float cx in across)
        {
            s.Box(cx - 0.3f, 0, 0.1f, cx + 0.3f, 0.2f, D - 0.1f, DK); s.Rect("+x", 0.2f, 0.06f, D - 0.4f, 0.14f, ORN);
            Sheet.Rec sole = s.On("-y", "the foot's cleats").Cut(0.06f, 0.08f, 0.54f, D - 0.28f, 0.07f);
            for (float v = 0.13f; v + 0.2f < D - 0.3f; v += 0.21f)
                sole.Stand(new[] { (0.06f, v), (0.3f, v + 0.1f), (0.3f, v + 0.2f), (0.06f, v + 0.1f) }, MID, false, 0.055f).Stand(new[] { (0.3f, v + 0.1f), (0.54f, v), (0.54f, v + 0.1f), (0.3f, v + 0.2f) }, MID, false, 0.055f);
            foreach (float cz in along)
            {
                s.Frustum(1, cx, cz, 0.13f, 0.13f, 0.2f, 0.82f, 0x8b93a3, 12);
                s.Frustum(1, cx, cz, 0.17f, 0.17f, 0.42f, 0.56f, ORN, 12, caps: false);
            }
        }
        s.Box(0, 0.82f, 0, W, 1, D, DP);
        var plate = s.On("+y", "the struts' heads, bolted");
        foreach (float u in across) foreach (float cz in along)
            plate.Hole(u, D - cz, 0.36f, 0.1f).Disc(u, D - cz, 0.19f, 0.045f, MID).Disc(u, D - cz, 0.13f, 0.08f, LT).Bolts(u, D - cz, 0.275f, 6, 0.04f, 0.04f);
    }
}
