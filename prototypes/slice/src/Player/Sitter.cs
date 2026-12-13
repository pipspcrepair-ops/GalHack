using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;
using Wildlife;

namespace Slice.Player;

/// <summary>
/// How a body sits on a seat: its hips <see cref="Rise"/> m over the seat, its thighs, lying along the seat, let down past its
/// front edge by at most <see cref="Tilt"/> radians, as far as the feet need to reach the floor; and where they can't, its shins
/// hanging <see cref="Swing"/> radians forward of straight down, clear of the seat.
/// <see cref="Rest0"/> and <see cref="Rest1"/>: the armrest each forearm (left, right) lies on, in the body's frame, or null where the arm hangs free.
/// </summary>
public readonly record struct SitPose(float Rise, float Tilt, float Swing = 0f, Aabb? Rest0 = null, Aabb? Rest1 = null);

/// <summary>
/// A body that sits, measured from itself: its rig (its proportions, and the pose it takes) and what is drawn of it, piece by
/// piece. One rule seats any of them (<see cref="SitOn"/>), the sleeper or anyone of the world; each body's measures once.
/// </summary>
public sealed class Sitter
{
    /// <summary>The gap a seated body keeps off the seat under it and the backrest behind it, m: none of it passes into the seat.</summary>
    public const float Gap = 0.005f;

    /// <summary>How far a seated thigh tilts down from the seat at most, radians: the hip's reach.</summary>
    const float ThighLimit = MathF.PI / 4f;

    /// <summary>A seated body's feet, and below its knees.</summary>
    static readonly string[] Soles = { "leg0f", "leg1f" }, Shins = { "leg0l", "leg1l", "leg0f", "leg1f" };

    public readonly HumanRig Rig;
    /// <summary>Each piece's triangles in the piece's own frame.</summary>
    readonly List<Vector3[]>[] _drawn;

    Sitter(HumanRig rig, List<Vector3[]>[] drawn) => (Rig, _drawn) = (rig, drawn);

    Figure F => Rig.Species.Figure;

    /// <summary>Anyone of the world, drawn as the people are drawn (the pieces of their body, <see cref="PersonView"/>).</summary>
    public static Sitter Of(Species s) => People.GetValue(s, sp =>
    {
        var rig = new HumanRig(sp);
        return new Sitter(rig, rig.Layout.Pieces.Select(p => Faces(MeshBuilder.For(p), Transform3D.Identity).ToList()).ToArray());
    });
    static readonly ConditionalWeakTable<Species, Sitter> People = new();

    /// <summary>A mesh's triangles, carried by <paramref name="to"/>.</summary>
    public static IEnumerable<Vector3[]> Faces(Mesh mesh, Transform3D to)
    {
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            var arrays = mesh.SurfaceGetArrays(s);
            Vector3[] v = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            int[] index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            int n = index.Length > 0 ? index.Length : v.Length;
            for (int k = 0; k + 2 < n; k += 3)
                yield return index.Length > 0 ? new[] { to * v[index[k]], to * v[index[k + 1]], to * v[index[k + 2]] } : new[] { to * v[k], to * v[k + 1], to * v[k + 2] };
        }
    }

    /// <summary>Every triangle of the body as posed, in its own frame (feet at the origin, -Z ahead); only those of the named pieces if given.</summary>
    public List<Vector3[]> Triangles(string[] pieces = null)
    {
        var all = new List<Vector3[]>();
        var names = Rig.Layout.Pieces;
        for (int i = 0; i < _drawn.Length; i++)
            if (pieces == null || pieces.Contains(names[i].Name))
                foreach (Vector3[] t in _drawn[i]) all.Add(new[] { Rig.Pose[i] * t[0], Rig.Pose[i] * t[1], Rig.Pose[i] * t[2] });
        return all;
    }

    /// <summary>Where a piece is in the pose (its joint), in the body's frame.</summary>
    public Vector3 At(string piece) => Rig.Pose[Rig.Layout.Pieces.FindIndex(p => p.Name == piece)].Origin;

    /// <summary>How far the rig's feet go up under hips sitting <paramref name="rise"/> m over a seat <paramref name="drop"/> m over the floor (it sits them at the lower leg's height).</summary>
    public static float Lift(Figure f, float drop, float rise) => drop + rise - (f.LowerLeg + 0.05f);

    /// <summary>Poses the body sitting on a seat <paramref name="drop"/> m over the floor under its feet.</summary>
    public void Pose(float drop, SitPose pose)
    {
        Rig.Drive(new Gesture { Feet = Vector3.Up * Lift(F, drop, pose.Rise), Sit = 1f });
        Legs(Rig, F, pose.Tilt, pose.Swing);
        Arms(Rig, drop, pose);
    }

    /// <summary>How far each thigh's drawn top stands over its bone halfway along, m (in the piece's frame, Z is up when it lies flat).</summary>
    float[] Thighs => _thighs ??= new[] { 0, 1 }.Select(side =>
    {
        int u = Rig.Layout.Pieces.FindIndex(q => q.Name == $"leg{side}u");
        float len = F.UpperLeg;
        return u < 0 ? 0f : _drawn[u].SelectMany(v => v).Where(v => v.Y > 0.4f * len && v.Y < 0.7f * len).Select(v => v.Z).DefaultIfEmpty(0f).Max();
    }).ToArray();
    float[] _thighs;

    /// <summary>How far the soles are drawn under the ankles, m (the shoes' own depth).</summary>
    float Sole => _sole ??= Rig.Layout.Pieces.Select((q, i) => (q, i)).Where(x => x.q.Name is "leg0f" or "leg1f")
        .SelectMany(x => _drawn[x.i].SelectMany(v => v)).Select(v => -v.Y).DefaultIfEmpty(F.Ankle).Max();
    float? _sole;

    /// <summary>
    /// What the body rests on when it sits, as posed: its thighs, and its seat, the body down to a thigh's thickness under the hips.
    /// What its dress hangs lower than that (a coat's skirts, a robe) rests on nothing, so where it would pass into a seat, the body
    /// doesn't fit the seat.
    /// </summary>
    List<Vector3[]> Resting()
    {
        var all = new List<Vector3[]>();
        var names = Rig.Layout.Pieces;
        float under = -2f * Thighs.Max();
        for (int i = 0; i < _drawn.Length; i++)
        {
            bool thigh = names[i].Name is "leg0u" or "leg1u";
            if (!thigh && names[i].Name != "body") continue;
            foreach (Vector3[] t in _drawn[i])
                if (thigh || t.All(v => v.Y >= under)) all.Add(new[] { Rig.Pose[i] * t[0], Rig.Pose[i] * t[1], Rig.Pose[i] * t[2] });
        }
        return all;
    }

    /// <summary>The body's eye as posed, in its frame: at its face, a head's radius ahead of the head's middle.</summary>
    public Vector3 Eye
    {
        get
        {
            int h = Rig.Layout.Pieces.FindIndex(q => q.Name == "head");
            return Rig.HeadPoint - Rig.Pose[h].Basis.Z.Normalized() * F.HeadRadius;
        }
    }

    /// <summary>
    /// The arms of a seated rig (owner, 13 Dec: "The elbows should go out, NOT in"), one rule for every seat and body. Where an
    /// armrest is in the arm's way (<see cref="SitPose.Rest0"/>, <see cref="SitPose.Rest1"/>) the forearm lies on it, <see cref="Gap"/>
    /// over its top. Elsewhere each hand rests on its thigh, part way to the knee, and the elbow goes back and out, as far out as
    /// the arm needs to hang clear of its own torso and thighs (<see cref="Touching"/>): bulky dress takes the elbows further out.
    /// </summary>
    public static void Arms(HumanRig rig, float drop, SitPose pose)
    {
        Sitter s = Of(rig.Species);
        // (Working out the spread poses the measuring rig, so both sides are worked out before either is laid on this one.)
        var spread = new[] { s.Spread(drop, pose, 0), s.Spread(drop, pose, 1) };
        if (rig == s.Rig) { rig.Drive(new Gesture { Feet = Vector3.Up * Lift(s.F, drop, pose.Rise), Sit = 1f }); Legs(rig, s.F, pose.Tilt, pose.Swing); }
        // Free first: on a rest, the forearm lies where the free one was, as near as the rest's top allows.
        for (int side = 0; side < 2; side++)
        {
            s.Out(rig, side, spread[side].Out, spread[side].Along, spread[side].Raise);
            if ((side == 0 ? pose.Rest0 : pose.Rest1) is Aabb rest && !s.OnRest(rig, side, rest)) s.Out(rig, side, spread[side].Out, spread[side].Along, spread[side].Raise);
        }
    }

    /// <summary>
    /// Where the hand goes on the thigh (a share of the way to the knee: the nearest past the belly) and how far out the elbow's pull
    /// goes (a multiple of back and down: the least that takes the arm clear of the torso and thighs), worked out once a seat pose.
    /// </summary>
    (float Out, float Along, float Raise) Spread(float drop, SitPose pose, int side)
    {
        var key = (drop, pose with { Rest0 = null, Rest1 = null }, side);
        if (_spread.TryGetValue(key, out var known)) return known;
        Rig.Drive(new Gesture { Feet = Vector3.Up * Lift(F, drop, pose.Rise), Sit = 1f });
        Legs(Rig, F, pose.Tilt, pose.Swing);
        // The hand as near the hip as it rests clear of the belly, lifted off the thigh where the thigh rises under it (toward the
        // hip, on a thigh let down); then the elbow out from the torso: each the least that does.
        float along = 0.4f, raise = 0f, k = 0f;
        bool Hand(string piece) => Touching(side).Any(t => t.By.StartsWith("hand") && t.Piece.StartsWith(piece));
        for (; along < 0.8f; along += 0.05f)
        {
            for (raise = 0f; raise < 0.1f; raise += 0.01f)
            {
                Out(Rig, side, MostSpread, along, raise);
                if (!Hand("leg")) break;
            }
            if (!Hand("")) break;
        }
        for (; k < MostSpread; k += 0.25f)
        {
            Out(Rig, side, k, along, raise);
            if (Touching(side).Count == 0) break;
        }
        return _spread[key] = (MathF.Min(k, MostSpread), MathF.Min(along, 0.8f), raise);
    }
    readonly Dictionary<(float, SitPose, int), (float, float, float)> _spread = new();
    const float MostSpread = 4f;

    /// <summary>The hand on the thigh, <paramref name="along"/> of the way to the knee, its palm <see cref="Gap"/> and <paramref name="raise"/> over the thigh's top; the elbow pulled back, down and <paramref name="spread"/> out.</summary>
    void Out(HumanRig rig, int side, float spread, float along, float raise)
    {
        Transform3D[] p = rig.Pose;
        var names = rig.Layout.Pieces;
        int body = names.FindIndex(q => q.Name == "body"), u = names.FindIndex(q => q.Name == $"leg{side}u"), l = names.FindIndex(q => q.Name == $"leg{side}l");
        if (body < 0 || u < 0 || l < 0) return;
        Basis torso = p[body].Basis;
        // On the thigh's top toward its outer side, the further out the further the elbow is pulled (from half the top's height to
        // its side): the hand out under the shoulder lets the elbow out.
        float wide = (0.5f + 0.25f * spread) * Thighs[side];
        Vector3 hip = p[u].Origin, knee = p[l].Origin, top = hip.Lerp(knee, along) + p[u].Basis.Z.Normalized() * Thighs[side] + torso.X * (side == 0 ? -wide : wide);
        Vector3 pole = (torso.Z + Vector3.Down * 0.5f + torso.X * (side == 0 ? -spread : spread)).Normalized();
        // Once to see where the hand hangs from the wrist, then again with its palm Gap over the thigh's top.
        Reach(rig, side, top, pole);
        float palm = Hands(rig, side).SelectMany(h => _drawn[h].SelectMany(v => v).Select(v => (p[h] * v).Y)).DefaultIfEmpty(top.Y).Min();
        Reach(rig, side, top + Vector3.Up * (top.Y - palm + Gap + raise), pole);
    }

    /// <summary>
    /// The forearm laid on an armrest's top, <see cref="Gap"/> over it at its lowest: its elbow out as far as the free arm had it (an
    /// elbow hangs off an armrest's outer edge), no lower than the free one, its wrist over the top and the hand on straight from
    /// it, flat; false where the upper arm can't reach it (the arm then hangs, and, in the armrest's way, doesn't fit the seat).
    /// </summary>
    bool OnRest(HumanRig rig, int side, Aabb rest)
    {
        Transform3D[] p = rig.Pose;
        var names = rig.Layout.Pieces;
        int u = names.FindIndex(q => q.Name == $"arm{side}u"), l = names.FindIndex(q => q.Name == $"arm{side}l"), body = names.FindIndex(q => q.Name == "body");
        if (u < 0 || l < 0 || body < 0) return false;
        float upper = F.UpperArmOf(side), fore = F.ForearmOf(side);
        Vector3 shoulder = p[u].Origin, across = p[body].Basis.X, free = p[l].Origin;
        // The wrist and hand their half width in from the top's edges.
        var hand = Hands(rig, side).SelectMany(h => _drawn[h].SelectMany(v => v).Select(v => p[h] * v)).Select(v => v.X).DefaultIfEmpty(0f).ToList();
        float r = MathF.Min(MathF.Max(_drawn[l].SelectMany(v => v).Max(v => new Vector2(v.X, v.Z).Length()), (hand.Max() - hand.Min()) / 2f), rest.Size.X / 2f);
        float hw = (hand.Max() - hand.Min()) / 2f, x = free.X, wx = Math.Clamp(x, rest.Position.X + r, rest.End.X - r);
        // (A hand wider than the top keeps its outer side in over the top's outer edge: it overhangs toward the seat.)
        wx = side == 0 ? MathF.Max(wx, rest.Position.X + hw) : MathF.Min(wx, rest.End.X - hw);
        float dx = x - shoulder.X, y = rest.End.Y + Gap, side2 = (wx - x) * (wx - x);
        if (upper * upper < dx * dx) return false;
        for (int pass = 0; pass < 2; pass++)
        {
            // The elbow over the armrest as low as the upper arm reaches and the free elbow was, behind the shoulder if the armrest goes back that far.
            float ey = MathF.Max(MathF.Max(y, free.Y), shoulder.Y - MathF.Sqrt(upper * upper - dx * dx)), dz = MathF.Sqrt(MathF.Max(0f, upper * upper - dx * dx - (shoulder.Y - ey) * (shoulder.Y - ey)));
            float ez = shoulder.Z + dz <= rest.End.Z ? shoulder.Z + dz : shoulder.Z - dz, drop = ey - y;
            if (drop * drop + side2 > fore * fore) return false;
            Vector3 elbow = new(x, ey, ez), wrist = new(wx, y, ez - MathF.Sqrt(fore * fore - drop * drop - side2));
            p[u] = Geo.Segment(shoulder, elbow, across);
            p[l] = Geo.Segment(elbow, wrist, across);
            foreach (int h in Hands(rig, side)) p[h] = new Transform3D(p[l].Basis, wrist);
            // Then the forearm and hand down onto the armrest, or up off it, by their lowest over its top.
            float low = Hands(rig, side).Append(l).SelectMany(i => _drawn[i].Select(tri => tri.Select(v => p[i] * v).ToArray()))
                .Select(tri => Lowest(tri, rest)).Where(v => v != null).Select(v => v.Value).DefaultIfEmpty(float.NaN).Min();
            if (float.IsNaN(low)) return false;
            y += rest.End.Y + Gap - low;
        }
        return true;
    }

    /// <summary>
    /// The seat pose with what the arms rest on: under each arm's forearm or hand, posed free, the highest part of the seat (or of what
    /// stands by it) above its pan, below the elbow and ahead of the shoulder (an armrest, a desk's top) carries the forearm instead.
    /// </summary>
    public SitPose Rested(float drop, SitPose pose, IReadOnlyList<Aabb> seat)
    {
        pose = pose with { Rest0 = null, Rest1 = null };
        Pose(drop, pose);
        Aabb? Rest(int side)
        {
            Vector3 shoulder = At($"arm{side}u"), elbow = At($"arm{side}l");
            int lower = Rig.Layout.Pieces.FindIndex(q => q.Name == $"arm{side}l");
            var under = ArmTriangles(side).Where(a => a.Piece == lower || Hands(Rig, side).Contains(a.Piece)).SelectMany(a => a.Tri).ToList();
            return seat.Where(b => b.End.Y > drop + 0.05f && b.End.Y < elbow.Y && b.Position.Z < shoulder.Z
                    && under.Any(v => v.X >= b.Position.X && v.X <= b.End.X && v.Z >= b.Position.Z && v.Z <= b.End.Z))
                .Select(b => (Aabb?)b).OrderByDescending(b => b.Value.End.Y).FirstOrDefault();
        }
        return pose with { Rest0 = Rest(0), Rest1 = Rest(1) };
    }

    /// <summary>An arm's triangles as posed: the upper arm, the forearm and the hand.</summary>
    List<(int Piece, Vector3[] Tri)> ArmTriangles(int side)
    {
        var names = Rig.Layout.Pieces;
        var all = new List<(int, Vector3[])>();
        foreach (int i in Hands(Rig, side).Append(names.FindIndex(q => q.Name == $"arm{side}u")).Append(names.FindIndex(q => q.Name == $"arm{side}l")).Where(i => i >= 0))
            foreach (Vector3[] tri in _drawn[i]) all.Add((i, tri.Select(v => Rig.Pose[i] * v).ToArray()));
        return all;
    }

    /// <summary>
    /// The shoulder an arm grows from, a share of its upper arm's length round the joint: the arm and torso (a coat's sleeve and
    /// body) meet inside it, as the shoulder's muscle wraps the arm half way down to the elbow.
    /// </summary>
    const float Shoulder = 0.5f;

    /// <summary>
    /// What of the body an arm, as posed, passes into outside its <see cref="Shoulder"/>: its torso and the thighs.
    /// None, for a body that sits: the body never passes through itself.
    /// </summary>
    public List<(string Piece, string By, Vector3 At)> Touching(int side)
    {
        var names = Rig.Layout.Pieces;
        var arm = ArmTriangles(side);
        if (arm.Count == 0) return new();
        Aabb reach = Bounds(arm.SelectMany(t => t.Tri)).Grow(0.01f);
        var hit = new List<(string, string, Vector3)>();
        Vector3 joint = At($"arm{side}u");
        float join = Shoulder * F.UpperArmOf(side);
        foreach (string piece in new[] { "body", "leg0u", "leg1u" })
        {
            int i = names.FindIndex(q => q.Name == piece);
            if (i < 0) continue;
            var near = _drawn[i].Select(tri => tri.Select(v => Rig.Pose[i] * v).ToArray()).Select(tri => (Tri: tri, Box: Bounds(tri))).Where(x => x.Box.Intersects(reach)).ToList();
            foreach (var (by, a) in arm)
            {
                Aabb box = Bounds(a);
                if (near.FirstOrDefault(b => box.Intersects(b.Box) && Meet(a, b.Tri, joint, join)).Tri is { } b)
                {
                    hit.Add((piece, names[by].Name, Rig.Pose[i].AffineInverse() * ((b[0] + b[1] + b[2]) / 3f)));
                    break;
                }
            }
        }
        return hit;
    }

    static Aabb Bounds(IEnumerable<Vector3> points)
    {
        Vector3 lo = Vector3.Inf, hi = -Vector3.Inf;
        foreach (Vector3 v in points) { lo = lo.Min(v); hi = hi.Max(v); }
        return new Aabb(lo, hi - lo);
    }

    static Aabb Bounds(Vector3[] tri) => new(tri[0].Min(tri[1]).Min(tri[2]), tri[0].Max(tri[1]).Max(tri[2]) - tri[0].Min(tri[1]).Min(tri[2]));

    /// <summary>Whether two triangles pass into each other: an edge of one crosses the other.</summary>
    static bool Meet(Vector3[] a, Vector3[] b, Vector3 joint, float join)
    {
        bool Counts(Vector3 from, Vector3 to, Vector3[] tri) => Crossing(from, to, tri) is float f && from.Lerp(to, f).DistanceTo(joint) > join;
        for (int k = 0; k < 3; k++)
            if (Counts(a[k], a[(k + 1) % 3], b) || Counts(b[k], b[(k + 1) % 3], a)) return true;
        return false;
    }

    /// <summary>Whether the segment from <paramref name="a"/> to <paramref name="b"/> crosses a triangle's inside, its ends excluded.</summary>
    internal static bool Crosses(Vector3 a, Vector3 b, Vector3[] tri) => Crossing(a, b, tri) != null;

    /// <summary>Where along the segment from <paramref name="a"/> to <paramref name="b"/> it crosses a triangle's inside (Möller–Trumbore), its ends excluded; null if it doesn't.</summary>
    static float? Crossing(Vector3 a, Vector3 b, Vector3[] tri)
    {
        Vector3 d = b - a, e1 = tri[1] - tri[0], e2 = tri[2] - tri[0], p = d.Cross(e2);
        float det = e1.Dot(p);
        if (MathF.Abs(det) < 1e-9f) return null;
        Vector3 s = a - tri[0];
        float u = s.Dot(p) / det;
        if (u < 0f || u > 1f) return null;
        Vector3 q = s.Cross(e1);
        float v = d.Dot(q) / det, k = e2.Dot(q) / det;
        return v >= 0f && u + v <= 1f && k > 0f && k < 1f ? k : null;
    }

    /// <summary>
    /// Re-reaches an arm (0 left, 1 right) from its shoulder to a wrist, the elbow toward <paramref name="pole"/>; the hand goes to
    /// the new wrist turned as the rig had it (a hand laid in the lap stays palm down).
    /// </summary>
    public static void Reach(HumanRig rig, int side, Vector3 wrist, Vector3 pole)
    {
        Transform3D[] p = rig.Pose;
        var names = rig.Layout.Pieces;
        int u = names.FindIndex(q => q.Name == $"arm{side}u"), l = names.FindIndex(q => q.Name == $"arm{side}l"), body = names.FindIndex(q => q.Name == "body");
        if (u < 0 || l < 0 || body < 0) return;
        Figure f = rig.Species.Figure;
        Vector3 shoulder = p[u].Origin, across = p[body].Basis.X;
        (Vector3 elbow, Vector3 at) = LeggedRig.SolveIK(shoulder, wrist, f.UpperArmOf(side), f.ForearmOf(side), pole);
        Vector3 was = p[l] * new Vector3(0f, f.ForearmOf(side), 0f);
        p[u] = Geo.Segment(shoulder, elbow, across);
        p[l] = Geo.Segment(elbow, at, across);
        Vector3 by = p[l] * new Vector3(0f, f.ForearmOf(side), 0f) - was;
        foreach (int h in Hands(rig, side)) p[h] = p[h].Translated(by);
    }

    /// <summary>An arm's hand pieces, one a shape (the rig shows one and folds the rest into the wrist).</summary>
    static IEnumerable<int> Hands(HumanRig rig, int side) => Enum.GetValues<HandShape>()
        .Select(shape => rig.Layout.Pieces.FindIndex(q => q.Name == HandMake.PieceName(shape, side))).Where(h => h >= 0);

    /// <summary>
    /// The legs of a seated rig: each thigh lies along the seat from its hip, toward the foot the rig set, and pivots down past the
    /// seat's front edge (no further than <paramref name="limit"/>) until a shin hanging straight down from its knee reaches the
    /// floor. The shin then swings from the knee to put the foot flat on the floor; where it can't reach, it hangs from the knee,
    /// <paramref name="swing"/> radians forward of straight down.
    /// </summary>
    public static void Legs(HumanRig rig, Figure f, float limit, float swing)
    {
        float sole = Of(rig.Species).Sole; // the ankle stands this far over the floor under a planted foot
        Transform3D[] p = rig.Pose;
        var names = rig.Layout.Pieces;
        for (int side = 0; side < 2; side++)
        {
            int u = names.FindIndex(q => q.Name == $"leg{side}u"), l = names.FindIndex(q => q.Name == $"leg{side}l"), ft = names.FindIndex(q => q.Name == $"leg{side}f");
            if (u < 0 || l < 0 || ft < 0) continue;
            Vector3 hip = p[u].Origin, along = (p[ft].Origin - hip) with { Y = 0f };
            along = along.LengthSquared() > 1e-6f ? along.Normalized() : Vector3.Forward;
            float tilt = MathF.Min(MathF.Asin(Math.Clamp((hip.Y - sole - f.LowerLeg) / f.UpperLeg, 0f, 1f)), limit);
            Vector3 knee = hip + (along * MathF.Cos(tilt) + Vector3.Down * MathF.Sin(tilt)) * f.UpperLeg;
            float fall = knee.Y - sole;
            Vector3 ankle = fall <= f.LowerLeg ? knee + Vector3.Down * fall + along * MathF.Sqrt(f.LowerLeg * f.LowerLeg - fall * fall)
                : knee + (Vector3.Down * MathF.Cos(swing) + along * MathF.Sin(swing)) * f.LowerLeg;
            p[u] = Geo.Segment(hip, knee, Vector3.Right);
            p[l] = Geo.Segment(knee, ankle, Vector3.Right);
            p[ft] = new Transform3D(Basis.Identity, ankle);
        }
    }

    /// <summary>
    /// How far the body, seated with its hips <paramref name="rise"/> m over a seat, and what it wears (a pack), reaches behind its
    /// hips within a span across (<paramref name="x0"/> to <paramref name="x1"/>) and up from the seat (<paramref name="y0"/> to
    /// <paramref name="y1"/>), m, with <see cref="Gap"/> to spare: from its triangles, cut to the span. -infinity where none of it is.
    /// </summary>
    public float Behind(float x0, float x1, float y0, float y1, float rise)
    {
        const float drop = 0.45f;
        Pose(drop, new(rise, 0f));
        float back = float.NegativeInfinity;
        foreach (Vector3[] tri in Triangles())
            if (Clip(tri, (0, x0, 1f), (0, x1, -1f), (1, drop + y0, 1f), (1, drop + y1, -1f)) is { } poly) back = MathF.Max(back, poly.Max(v => v.Z));
        return back + Gap;
    }

    /// <summary>
    /// How the body sits on its seat, one rule for every seat and every body, posed on a seat <paramref name="drop"/> m over the
    /// floor under its feet. The thighs lie along the seat and pivot down over its front edge, as little as the feet need to reach
    /// the floor and no more than <see cref="ThighLimit"/>; at each tilt the hips rise until the body's own underside (seat bone
    /// and thighs, from its triangles) rests <see cref="Gap"/> over each part of <paramref name="seat"/> (the boxes whose top is
    /// the seat's, in the body's frame), so the thighs ride over that edge. Where the feet can't reach even then, the thighs lie
    /// along the seat and the feet hang clear.
    /// </summary>
    public SitPose SitOn(float drop, IReadOnlyList<Aabb> seat)
    {
        float rise = 0.09f;
        SitPose Tilted(float tilt)
        {
            for (int i = 0; i < 24; i++)
            {
                Pose(drop, new(rise, tilt));
                float gap = float.MaxValue;
                foreach (Vector3[] tri in Resting())
                    foreach (Aabb box in seat)
                        if (Lowest(tri, box) is float low) gap = MathF.Min(gap, low - box.End.Y);
                if (gap == float.MaxValue || gap >= Gap && gap < Gap + 0.0005f) break;
                rise += Gap + 0.0002f - gap;
            }
            return new(rise, tilt);
        }
        bool Planted(SitPose pose)
        {
            Pose(drop, pose);
            return Triangles(Soles).SelectMany(v => v).Min(v => v.Y) < 0.0001f;
        }
        // The least tilt that plants the feet: stepped up a degree at a time (the hips' rise over the edge can outrun the knees'
        // fall, so a steeper tilt is not always lower), then halved down to between that step and the one before.
        SitPose sit = Tilted(0f);
        const float step = MathF.PI / 180f;
        float planted = float.NaN;
        for (float t = 0f; t <= ThighLimit + 1e-4f && float.IsNaN(planted); t += step)
            if (Planted(Tilted(t))) planted = t;
        if (planted > 0f) sit = Tilted(Least(planted - step, planted, t => Planted(Tilted(t))));
        else if (float.IsNaN(planted))
        {
            // Hanging: the shins swing forward from the knees as little as keeps them clear of the seat.
            SitPose flat = sit;
            bool Clear(float swing)
            {
                Pose(drop, flat with { Swing = swing });
                foreach (Vector3[] tri in Triangles(Shins))
                    foreach (Aabb box in seat)
                        if (Lowest(tri, box) is float low && low - box.End.Y < Gap) return false;
                return true;
            }
            if (!Clear(0f)) sit = flat with { Swing = Least(0f, MathF.PI / 2f, Clear) };
        }
        // The tilt the legs take (no more than the feet need), read back off the pose.
        Pose(drop, sit);
        Vector3 hip = At("leg0u"), knee = At("leg0l");
        return sit with { Tilt = MathF.Asin(Math.Clamp((hip.Y - knee.Y) / (knee - hip).Length(), 0f, 1f)) };
    }

    /// <summary>
    /// Whether the body as posed is clear of every box (in its frame), and of itself (its arms of its torso and thighs, <see cref="Touching"/>): not one of its triangles passes into any, by separating axes;
    /// touching is not passing in (owner: nothing passes through shapes). A body not clear of a seat doesn't fit it.
    /// </summary>
    public bool Clear(IReadOnlyList<Aabb> boxes)
        => Touching(0).Count == 0 && Touching(1).Count == 0 && Outside(boxes);

    /// <summary>Whether the body as posed is clear of every box, by its triangles (whether it passes through itself aside).</summary>
    public bool Outside(IReadOnlyList<Aabb> boxes)
    {
        foreach (Vector3[] tri in Triangles())
            foreach (Aabb box in boxes)
                if (Into(tri, box)) return false;
        return true;
    }

    /// <summary>Whether a triangle passes into a box: no separating axis among the box's faces, the triangle's and their edges' crossings.</summary>
    internal static bool Into(Vector3[] tri, Aabb box)
    {
        Vector3 c = box.GetCenter(), h = box.Size / 2f, a = tri[0] - c, b = tri[1] - c, d = tri[2] - c;
        bool Apart(Vector3 axis)
        {
            if (axis.LengthSquared() < 1e-12f) return false;
            float p0 = a.Dot(axis), p1 = b.Dot(axis), p2 = d.Dot(axis);
            float r = h.X * MathF.Abs(axis.X) + h.Y * MathF.Abs(axis.Y) + h.Z * MathF.Abs(axis.Z);
            return MathF.Min(p0, MathF.Min(p1, p2)) >= r || MathF.Max(p0, MathF.Max(p1, p2)) <= -r;
        }
        foreach (Vector3 u in new[] { Vector3.Right, Vector3.Up, Vector3.Back })
        {
            if (Apart(u)) return false;
            foreach (Vector3 e in new[] { b - a, d - b, a - d })
                if (Apart(u.Cross(e))) return false;
        }
        return !Apart((b - a).Cross(d - a));
    }

    /// <summary>The least value in <paramref name="lo"/>..<paramref name="hi"/> that passes <paramref name="ok"/> (which <paramref name="hi"/> does), by halving.</summary>
    static float Least(float lo, float hi, Func<float, bool> ok)
    {
        for (int i = 0; i < 16; i++)
        {
            float mid = 0.5f * (lo + hi);
            if (ok(mid)) hi = mid; else lo = mid;
        }
        return hi;
    }

    /// <summary>The lowest point of a triangle over a box's footprint (its x and z) and above its bottom, or null where it passes beside or under it.</summary>
    static float? Lowest(Vector3[] tri, Aabb box) =>
        Clip(tri, (0, box.Position.X, 1f), (0, box.End.X, -1f), (2, box.Position.Z, 1f), (2, box.End.Z, -1f), (1, box.Position.Y, 1f)) is { } poly ? poly.Min(v => v.Y) : null;

    /// <summary>A triangle cut to the planes given (axis, value, +1 to keep above it or -1 below), or null if nothing is left.</summary>
    internal static List<Vector3> Clip(Vector3[] tri, params (int axis, float at, float keep)[] planes)
    {
        var poly = new List<Vector3>(tri);
        foreach (var (axis, at, keep) in planes)
        {
            var cut = new List<Vector3>(poly.Count + 2);
            for (int k = 0; k < poly.Count; k++)
            {
                Vector3 a = poly[k], b = poly[(k + 1) % poly.Count];
                float da = (a[axis] - at) * keep, db = (b[axis] - at) * keep;
                if (da >= 0f) cut.Add(a);
                if (da >= 0f != db >= 0f) cut.Add(a.Lerp(b, da / (da - db)));
            }
            if ((poly = cut).Count == 0) return null;
        }
        return poly;
    }
}
