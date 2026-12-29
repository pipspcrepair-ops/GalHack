using System;
using System.Collections.Concurrent;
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
/// <see cref="Rest0"/> and <see cref="Rest1"/>: the top each forearm (left, right) lies on (an armrest's, a desk's), in the body's frame, or null where the hand rests on the thigh.
/// </summary>
/// <param name="Seat">The seat's part boxes and those of what stands by it, in the body's frame: its arms keep out of them.</param>
public readonly record struct SitPose(float Rise, float Tilt, float Swing = 0f, Aabb? Rest0 = null, Aabb? Rest1 = null, Aabb[] Seat = null);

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
    /// <summary>Each piece's triangles in the piece's own frame, and of them its dress (its cloth, <see cref="Prim.Cloth"/>) and the rest.</summary>
    readonly List<Vector3[]>[] _drawn, _cloth, _bare;

    Sitter(HumanRig rig) => (Rig, _drawn, _cloth, _bare, _goals) = (rig, Drawn(rig, q => true), Drawn(rig, q => q.Cloth), Drawn(rig, q => !q.Cloth), new());
    Sitter(Sitter of) => (Rig, _drawn, _cloth, _bare, _goals) = (new HumanRig(of.Rig.Species), of._drawn, of._cloth, of._bare, of._goals);

    /// <summary>The same body on a rig of its own, for a worker to pose: the arms' goals it works out are known to the body itself too.</summary>
    public Sitter Again() => new(this);

    /// <summary>Each piece's triangles of the parts that are <paramref name="which"/>, in the piece's frame.</summary>
    static List<Vector3[]>[] Drawn(HumanRig rig, Func<Prim, bool> which) => rig.Layout.Pieces.Select(p =>
    {
        var b = new MeshBuilder();
        foreach (Prim q in p.Prims) if (which(q)) b.Add(q);
        return Faces(b.Commit(), Transform3D.Identity).ToList();
    }).ToArray();

    Figure F => Rig.Species.Figure;

    /// <summary>Anyone of the world, drawn as the people are drawn (the pieces of their body, <see cref="PersonView"/>).</summary>
    public static Sitter Of(Species s) => People.GetValue(s, sp => new Sitter(new HumanRig(sp)));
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
    public List<Vector3[]> Triangles(string[] pieces = null) => Posed(_drawn, pieces);

    /// <summary>Triangles of the named pieces (all if none) as posed, in the body's frame.</summary>
    List<Vector3[]> Posed(List<Vector3[]>[] drawn, string[] pieces = null)
    {
        var all = new List<Vector3[]>();
        var names = Rig.Layout.Pieces;
        for (int i = 0; i < drawn.Length; i++)
            if (pieces == null || pieces.Contains(names[i].Name))
                foreach (Vector3[] t in drawn[i]) all.Add(new[] { Rig.Pose[i] * t[0], Rig.Pose[i] * t[1], Rig.Pose[i] * t[2] });
        return all;
    }

    /// <summary>Where a piece is in the pose (its joint), in the body's frame.</summary>
    public Vector3 At(string piece) => Rig.Pose[Rig.Layout.Pieces.FindIndex(p => p.Name == piece)].Origin;

    /// <summary>How far the rig's feet go up under hips sitting <paramref name="rise"/> m over a seat <paramref name="drop"/> m over the floor (it sits them at the lower leg's height).</summary>
    public static float Lift(Figure f, float drop, float rise) => drop + rise - (f.LowerLeg + 0.05f);

    /// <summary>Poses the body sitting on a seat <paramref name="drop"/> m over the floor under its feet.</summary>
    public void Pose(float drop, SitPose pose)
    {
        Lap(drop, pose);
        Arms(Rig, drop, pose);
        // (After the arms: working out their goals drives the rig afresh, and the tail takes what room they leave.)
        if (pose.Seat != null) Tail(pose.Seat);
    }

    /// <summary>
    /// The body seated by its hips and legs alone, its arms as the seated gesture leaves them: all <see cref="SitOn"/> reads (the
    /// buttocks and thighs, the shins and soles), so it never works out arms for a pose it only tries.
    /// </summary>
    void Lap(float drop, SitPose pose)
    {
        Rig.Drive(new Gesture { Feet = Vector3.Up * Lift(F, drop, pose.Rise), Sit = 1f });
        _pelvis = At("body");
        Legs(Rig, F, pose.Tilt, pose.Swing);
    }

    /// <summary>
    /// A seated tail, one rule for every kind (owner, 14 Dec: "Side, then lap, else refuse", "Behind first if open"), its ways
    /// tried in order: as the body carries it, where that clears (a stub, mostly); else from where it leaves the back, straight back only as far as it must to clear the body, then back and down at 45 degrees in the midplane
    /// to the pan's height (so even a stub's end hangs under its root); where nothing stands behind the hips, on down over the
    /// pan's back edge to the floor; else out to one side past the pan's edge and 45 degrees out and down over it to the floor
    /// (the nearer edge first); blocked, out past the hips and thigh and forward along its outside, over the pan's front edge so; none clears
    /// (<see cref="TailClear"/>), the seat is refused (<see cref="Refusal"/>). It passes its own radius and <see cref="Gap"/> beside all
    /// it passes and lies its depth and Gap over what is under it, and a corner it turns half a bone further (a bone cuts a corner by at most that). Chairs keep their shape; a tail
    /// behind the hips sits the body forward as a pack does (<see cref="Behind"/>, which lays it the same way).
    /// </summary>
    void Tail(Aabb[] seat)
    {
        int[] bones = TailBones;
        TailWay = bones.Length == 0 ? "none" : "carried";
        if (bones.Length == 0 || TailClear(bones, seat) is not { } carried) return;
        float r = FolkBody.TailRoot(F), seg = FolkBody.TailLength(F) / bones.Length, off = TailRadius + Gap, lie = TailDepth + Gap, corner = off + seg / 2f;
        Vector3 root = Rig.Pose[bones[0]].Origin, across = Rig.Pose[Index("body")].Basis.X.Normalized();
        // (Its way is laid by the body and the dress riding it, not the arms: they are posed by the seat, and Behind lays it without
        // one, so the two would part. TailClear still keeps it off them.)
        var arms = Hands(Rig, 0).Concat(Hands(Rig, 1)).Select(i => Rig.Layout.Pieces[i].Name).Concat(new[] { "arm0u", "arm0l", "arm1u", "arm1l" }).ToHashSet();
        var body = Triangles(Rig.Layout.Pieces.Select(q => q.Name).Where(n => !n.StartsWith("tail") && !arms.Contains(n)).ToArray());
        // (It leaves the back where the body's back is behind its root, its root radius in.)
        float back = body.Select(t => Clip(t, (0, root.X - r, 1f), (0, root.X + r, -1f), (1, root.Y - r, 1f), (1, root.Y + r, -1f))).Where(q => q != null).SelectMany(q => q).Select(v => v.Z).DefaultIfEmpty(root.Z).Max();
        root.Z = MathF.Max(root.Z, back - r);
        var pan = seat.Where(q => q.End.Y <= _pelvis.Y && q.Position.X <= root.X && q.End.X >= root.X).ToList();
        float h = pan.Count > 0 ? MathF.Min(root.Y, pan.Max(q => q.End.Y) + lie) : root.Y;
        // (Over the pan's side or front edge it turns 45 degrees out and down, so it hangs from the edge: a bone cuts that corner by at
        // most tan 22.5 degrees of half its length.)
        float edge = off + seg / 2f * MathF.Tan(MathF.PI / 8f), front = pan.Count > 0 ? pan.Min(q => q.Position.Z) - edge : root.Z - seg;
        // (The body and the dress riding it cut to the heights the tail passes down from its root. Behind it, the crease the tail
        // lies in at the pan's height: as far back as its run (straight back at the root's height, then 45 degrees down) clears every
        // point of them, a point under the pan's height as if at it, one over the root's as if at that. A plane's furthest over a
        // clipped triangle is at a corner, so the corners do.)
        var band = body.Select(t => Clip(t, (1, h - lie, 1f), (1, root.Y + off, -1f))).Where(q => q != null).SelectMany(q => q).ToList();
        float down = root.Y - h, crease = band.Select(v => v.Z + corner + Math.Clamp(v.Y, h, root.Y) - h).Append(root.Z + down).Max();
        float top = pan.Count > 0 ? pan.Max(q => q.End.Y) : 0f, length = FolkBody.TailLength(F);
        List<Vector3> From(float z) => new() { root, new(root.X, root.Y, z - down), new(root.X, h, z) };
        var ways = new List<(string Way, List<Vector3> Path)>();
        // 1. Down behind, over the pan's back edge, where nothing stands behind the hips (no backrest: a bench, a stool).
        if (!seat.Any(q => q.End.Y > top + Gap && q.Position.X < root.X + off && q.End.X > root.X - off && q.End.Z > root.Z))
        {
            float z = MathF.Max(crease, (pan.Count > 0 ? pan.Max(q => q.End.Z) : root.Z) + corner);
            var path = From(z);
            path.Add(new(root.X, lie, z));
            path.Add(new(root.X, lie, z + length));
            ways.Add(("behind", path));
        }
        // 2. Out the side, down over the pan's edge, the nearer first; 3. out past the hips and along the thigh, over the pan's front edge.
        float Edge(float s) => pan.Count > 0 ? s * (s < 0f ? pan.Min(q => q.Position.X) : pan.Max(q => q.End.X)) + edge : MathF.Abs(root.X) + seg;
        var sides = new[] { 1f, -1f }.OrderBy(Edge).ToArray();
        float fall = h - lie;
        foreach (bool lap in new[] { false, true })
            foreach (float s in sides)
            {
                float x = s * (lap ? band.Select(v => s * v.X).DefaultIfEmpty(0f).Max() + corner : Edge(s)), z = lap ? front : crease;
                var path = From(crease);
                path.Add(new(x, h, crease));
                if (lap) path.Add(new Vector3(x, h, front));
                Vector3 over = lap ? new(0f, 0f, -1f) : new(s, 0f, 0f);
                path.Add(new Vector3(x, lie, z) + over * fall);
                path.Add(new Vector3(x + s * length, lie, z) + over * fall);
                ways.Add(($"{(lap ? "lap" : "side")} {(s < 0f ? "left" : "right")}", path));
            }
        var blocked = new List<string> { $"carried: {carried}" };
        foreach (var (way, path) in ways)
        {
            Walk(bones, path, seg, across);
            if (TailClear(bones, seat) is not { } why) { TailWay = way; return; }
            blocked.Add($"{way}: {why}");
        }
        TailWay = "blocked (" + string.Join("; ", blocked) + ")";
    }

    /// <summary>How far the drawn tail stands out from its bones at most (a bushy tail's fur, a fan's feathers), m: the tail passes this and <see cref="Gap"/> beside all it passes.</summary>
    public float TailRadius => _tailRadius ??= TailBones.SelectMany(i => _drawn[i]).SelectMany(t => t).Select(v => new Vector2(v.X, v.Z).Length()).DefaultIfEmpty(0f).Max();
    float? _tailRadius;

    /// <summary>
    /// How far the drawn tail stands out of the plane its bones lay it in (<see cref="Walk"/>: level across it), m: the tail lies this
    /// and <see cref="Gap"/> over what it lies on or passes over (a fan's feathers lie flat; a bushy tail's fur stands as far all round).
    /// </summary>
    public float TailDepth => _tailDepth ??= TailBones.SelectMany(i => _drawn[i]).SelectMany(t => t).Select(v => MathF.Abs(v.Z)).DefaultIfEmpty(0f).Max();
    float? _tailDepth;

    /// <summary>The way the seated tail went (<see cref="Tail"/>): none, carried (as the body carries it), behind, side or lap, left or right; or blocked, with what blocked each way.</summary>
    public string TailWay { get; private set; } = "none";

    /// <summary>The tail's bones (none for a body without one).</summary>
    int[] TailBones => _tailBones ??= Enumerable.Range(0, FolkBody.TailBones(F)).Select(i => Index($"tail{i}")).Where(i => i >= 0).ToArray();
    int[] _tailBones;

    /// <summary>Whether the tail as posed clears the boxes (the body's frame), the body and its dress (<see cref="TailClear"/>); true without one.</summary>
    public bool TailClears(IReadOnlyList<Aabb> boxes) => TailBones.Length == 0 || TailClear(TailBones, boxes) == null;

    /// <summary>Lays a chain of bones along a path, each joint a bone's length from the last on it (the last way on past its end), each level across.</summary>
    void Walk(int[] bones, List<Vector3> path, float seg, Vector3 across)
    {
        Vector3 at = path[0];
        int k = 0;
        foreach (int bone in bones)
        {
            Vector3? to = null;
            for (; k < path.Count - 1 && to == null; k++)
            {
                // Where the path's leg k leaves the sphere about the joint, past it.
                Vector3 a = path[k], d = path[k + 1] - a;
                float len = d.Length();
                if (len < 1e-5f) continue;
                float along = (at - a).Dot(d / len), perp = (at - a).LengthSquared() - along * along, reach = seg * seg - perp;
                if (reach < 0f) continue;
                float t = along + MathF.Sqrt(reach);
                if (t <= len) { to = a + d / len * t; break; }
            }
            Vector3 end = to ?? at + (path[^1] - path[^2]).Normalized() * seg, dir = (end - at).Normalized();
            // (Its plane level across it, as a tail lies on what is under it; one hanging straight down, across the body.)
            Rig.Pose[bone] = Geo.Segment(at, end, MathF.Abs(dir.Y) < 0.95f ? Vector3.Up.Cross(dir) : across, seg);
            at = end;
        }
    }

    /// <summary>
    /// What keeps the tail as posed from clearing the seat (a part of it in one of its parts, or nearer than Gap where one stands
    /// higher than the hips, <see cref="Crowds"/>), the body, arms and the dress riding them (it meets one but within its root's
    /// sphere, <see cref="TailRoot"/> drawn tail radii across, where it joins the body), or the floor; null where it clears them all.
    /// </summary>
    string TailClear(int[] bones, IReadOnlyList<Aabb> seat)
    {
        var tail = bones.SelectMany(i => _drawn[i].Select(t => (Piece: Rig.Layout.Pieces[i].Name, Tri: t.Select(v => Rig.Pose[i] * v).ToArray()))).ToList();
        if (tail.FirstOrDefault(t => t.Tri.Any(v => v.Y < 0f)) is { Tri: not null } low) return $"{low.Piece} under the floor";
        for (int b = 0; b < seat.Count; b++)
            if (tail.FirstOrDefault(t => Crowds(t.Tri, seat[b])) is { Tri: not null } hit) return $"{hit.Piece} crowds box {b}";
        Vector3 root = Rig.Pose[bones[0]].Origin;
        float joined = TailRoot * TailRadius;
        Aabb reach = Bounds(tail.SelectMany(t => t.Tri)).Grow(Gap);
        var names = Rig.Layout.Pieces.Select(q => q.Name).Where(n => !n.StartsWith("tail")).ToArray();
        var body = names.SelectMany(n => Triangles(new[] { n }).Where(t => Bounds(t).Intersects(reach)).Select(t => (Piece: n, Tri: t, Box: Bounds(t)))).ToList();
        foreach (var t in tail)
            foreach (var q in body)
                if (q.Box.Intersects(Bounds(t.Tri)) && Meet(t.Tri, q.Tri, at => at.DistanceTo(root) > joined) is Vector3 at)
                    return $"{t.Piece} meets its {q.Piece} {at.DistanceTo(root) * 100f:F0} cm from the root";
        return null;
    }

    /// <summary>How far round its root, in the drawn tail's radii (<see cref="TailRadius"/>: a bushy tail's fur), a tail may meet the body: where it joins it (as the upper arm in the shoulder's sphere).</summary>
    const float TailRoot = 2f;

    /// <summary>How far a thigh's drawn top (the dress riding it and all) stands over its bone a share <paramref name="t"/> of the way to the knee, m (in the piece's frame, Z is up when it lies flat).</summary>
    float ThighTop(int side, float t)
    {
        int u = Rig.Layout.Pieces.FindIndex(q => q.Name == $"leg{side}u");
        float at = t * F.UpperLeg, top = 0f;
        // Where the drawn thigh's edges cross there (a drawn leg may have no point there, only its two ends' rings).
        if (u >= 0)
            foreach (Vector3[] tri in _drawn[u])
                for (int k = 0; k < 3; k++)
                {
                    Vector3 a = tri[k], b = tri[(k + 1) % 3];
                    if ((a.Y - at) * (b.Y - at) <= 0f && a.Y != b.Y) top = MathF.Max(top, a.Lerp(b, (at - a.Y) / (b.Y - a.Y)).Z);
                }
        return top;
    }

    /// <summary>How far the soles are drawn under the ankles, m (the shoes' own depth).</summary>
    float Sole => _sole ??= Rig.Layout.Pieces.Select((q, i) => (q, i)).Where(x => x.q.Name is "leg0f" or "leg1f")
        .SelectMany(x => _drawn[x.i].SelectMany(v => v)).Select(v => -v.Y).DefaultIfEmpty(F.Ankle).Max();
    float? _sole;

    /// <summary>What the body rests on when it sits, as posed: its torso and thighs, the dress riding them and all.</summary>
    List<Vector3[]> Resting() => Triangles(new[] { "body", "leg0u", "leg1u" });

    /// <summary>The torso's joint as posed, the hips (in the body's frame).</summary>
    Vector3 _pelvis;

    /// <summary>A piece's index in the rig, by name (-1 if it has none).</summary>
    int Index(string piece) => Rig.Layout.Pieces.FindIndex(q => q.Name == piece);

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
    /// The arms of a seated rig, one rule for every seat and body (owner, 13 Dec: "The elbows should go out, NOT in", "otherwise we
    /// have the clipping we are seeing"): each arm reaches its wrist to one place by two-bone IK, its elbow toward one pole, both
    /// worked out once a seat pose (<see cref="Goal"/>). One pass, no search, for a pose this body's worker has worked out: so whoever draws one
    /// asks the body the pose was worked out for, whatever the rig wears. Measured on this body's own rig: a worker's
    /// (<see cref="Again"/>) never poses the one its species shares, which others pose at the same time.
    /// </summary>
    public void Arms(HumanRig rig, float drop, SitPose pose)
    {
        // (Working out a goal poses the measuring rig, so both are worked out before either is laid on this one.)
        var goal = new[] { Goal(drop, pose, 0), Goal(drop, pose, 1) };
        for (int side = 0; side < 2; side++) Reach(rig, side, goal[side].Wrist, goal[side].Pole, goal[side].Palm, goal[side].Shape);
    }

    /// <summary>
    /// Where a seated arm's wrist goes, the way its elbow points and its palm faces, on the measuring rig: one rule, the first of a
    /// fixed order of poses (<see cref="Poses"/>) that is <see cref="Comfortable"/> and clears the seat's parts and the body, dress
    /// and all (<see cref="ArmIn"/>, <see cref="Touching"/>); none, the last, and <see cref="Refusal"/> refuses the seat.
    /// </summary>
    (Vector3 Wrist, Vector3 Pole, Vector3 Palm, HandShape Shape) Goal(float drop, SitPose pose, int side)
    {
        Aabb? rest = side == 0 ? pose.Rest0 : pose.Rest1;
        var key = (drop, pose with { Rest0 = side == 0 ? rest : null, Rest1 = side == 1 ? rest : null }, side);
        if (_goals.TryGetValue(key, out var known)) { SetArmWhy(side, known.Blocked); return known.Goal; }
        _searched++;
        Rig.Drive(new Gesture { Feet = Vector3.Up * Lift(F, drop, pose.Rise), Sit = 1f });
        Legs(Rig, F, pose.Tilt, pose.Swing);
        Aabb[] seat = pose.Seat ?? Array.Empty<Aabb>();
        (Vector3 Wrist, Vector3 Pole, Vector3 Palm, HandShape Shape) last = default;
        var blocked = new List<string>();
        foreach (var way in Poses(side, rest, seat))
        {
            Reach(Rig, side, (last = way).Wrist, way.Pole, way.Palm, way.Shape);
            int box = Enumerable.Range(0, seat.Length).FirstOrDefault(b => ArmIn(side, new[] { seat[b] }), -1);
            string why = !Comfortable(side) ? "uncomfortable" : box >= 0 ? $"in box {box}" : Touching(side).FirstOrDefault() is { Piece: not null } t ? $"its {t.Piece} meets its {t.By} at ({t.At.X * 100f:F0}, {t.At.Y * 100f:F0}, {t.At.Z * 100f:F0}) cm in it, {t.FromJoint * 100f:F0} cm out" : null;
            if (why == null) break;
            blocked.Add($"{blocked.Count + 1}: {why}");
        }
        _goals[key] = (last, string.Join("; ", blocked));
        SetArmWhy(side, _goals[key].Blocked);
        return last;
    }
    /// <summary>The goals worked out, each with what blocked the arm's poses before the one it took, in order (<see cref="Poses"/>; the last is the hanging one). One for a body and those on rigs of their own (<see cref="Again"/>).</summary>
    readonly ConcurrentDictionary<(float, SitPose, int), ((Vector3 Wrist, Vector3 Pole, Vector3 Palm, HandShape Shape) Goal, string Blocked)> _goals;
    /// <summary>How many arms' goals the calling thread has worked out: the one that draws, none (100 to 300 ms each beside a cockpit's hundreds of parts).</summary>
    public static int Searched => _searched;
    [ThreadStatic] static int _searched;
    string _armWhy0 = "", _armWhy1 = "";
    /// <summary>What blocked each of a seated arm's poses before the one it took (<see cref="Goal"/>), as last posed; empty where the first cleared.</summary>
    public string ArmWhy(int side) => side == 0 ? _armWhy0 : _armWhy1;
    void SetArmWhy(int side, string why) { if (side == 0) _armWhy0 = why; else _armWhy1 = why; }

    /// <summary>
    /// A seated arm's poses, in the one order they are tried (PLANNING, 14 Dec): (1) forearm on the top it rests on
    /// (<see cref="SitPose.Rest0"/>: an armrest's, a desk's), elbow on top (<see cref="OnTop"/>); (2) the hand on its thigh
    /// (<see cref="Thigh"/>); (3) the arm hanging at its side (<see cref="Hanging"/>). A hand resting on something lies palm down
    /// (owner, 14 Dec: "palms would be face down when sitting"), flat on it, then lifted or lowered once so the lowest of the hand
    /// and forearm lies <see cref="Gap"/> over the top or the thigh and the dress riding it (<see cref="Above"/>).
    /// </summary>
    IEnumerable<(Vector3 Wrist, Vector3 Pole, Vector3 Palm, HandShape Shape)> Poses(int side, Aabb? rest, Aabb[] seat)
    {
        // (The forearm slopes down onto the top no more than RestSlope; the whole hand lies on it (OnTop), tipped at the wrist no more than WristBend (Lay).)
        if (rest is Aabb top && OnTop(side, top) is var (elbow, onTop, curl) && elbow.Y - onTop.Y <= F.ForearmOf(side) * MathF.Sin(RestSlope))
            if (Lay(side, onTop, elbow - At($"arm{side}u"), Vector3.Down, top, curl ? HandShape.Curl : HandShape.Open) is { } laid) yield return laid;
        if (Thigh(side) is var (wrist, palm))
        {
            // (The elbow down and back by the side, as it hangs, out as little as clears the torso: the forearm slopes down and
            // forward onto the thigh.)
            // The wrist goes out with it, from the thigh's crest across its outer half, so the hand lies along the thigh rather than
            // turning in to the belly (coordinator, 14 Dec: the elbow passes outside a bag at the hip).
            Basis torso = Rig.Pose[Index("body")].Basis;
            Vector3 outward = torso.X.Normalized() * (side == 0 ? -1f : 1f);
            for (int i = 0; i < ElbowOut.Length; i++)
            {
                Vector3 across = outward * (Radius($"leg{side}u") * i / 8f);
                if (Lay(side, wrist + across, Vector3.Down + torso.Z.Normalized() + outward * ElbowOut[i], palm, null, HandShape.Open) is { } laid) yield return laid;
            }
        }
        yield return Hanging(side, seat);
    }

    /// <summary>
    /// A hand laid on what it rests on (a <paramref name="top"/>, or its thigh): reached to the wrist, palm facing
    /// <paramref name="palm"/>, then lifted or lowered once so the lowest of the hand and forearm lies <see cref="Gap"/> over it
    /// (<see cref="Above"/>), and the hand tipped down at the wrist till its fingers' end does too (a forearm thicker than the hand
    /// would hold it off); null where that tips it more than <see cref="WristBend"/> (something under the forearm holds the hand off what
    /// it would rest on, or it hangs past its end: it can't lie flat on it).
    /// </summary>
    (Vector3 Wrist, Vector3 Pole, Vector3 Palm, HandShape Shape)? Lay(int side, Vector3 wrist, Vector3 pole, Vector3 palm, Aabb? top, HandShape shape)
    {
        Reach(Rig, side, wrist, pole, palm, shape);
        float lift = Gap - (Above(side, top, true) ?? Gap), off = (Above(side, top) ?? Gap) + lift - Gap;
        // (Tipped about the wrist by the furthest along the fingers of its underside's lowest points: the hand as drawn, its fingers
        // and all, that reaches down to it first.)
        Vector3 fingers = Rig.Pose[Hands(Rig, side).First()].Basis.Y.Normalized(), at = WristAt(side);
        var points = HandPoints(side).ToList();
        float lowest = points.Min(v => v.Y), lever = points.Where(v => v.Y <= lowest + 0.002f).Max(v => (v - at).Dot(fingers));
        float tip = lever > 1e-3f ? MathF.Asin(Math.Clamp(off / lever, 0f, 1f)) : 0f;
        if (tip > WristBend) return null;
        Vector3 laid = palm.Normalized() * MathF.Cos(tip) - fingers * MathF.Sin(tip);
        wrist += Vector3.Up * lift;
        if (shape == HandShape.Curl && top is Aabb t)
        {
            // Curled over the top's end: the wrist along the top till the folded fingers, as tipped, pass its end Gap off it
            // (where they pass it, between its bottom and top), and none of the palm short of its knuckle row past the end.
            Reach(Rig, side, wrist, pole, laid, shape);
            int c = Index(HandMake.PieceName(HandShape.Curl, side));
            float near = _drawn[c].Select(tri => Clip(tri.Select(v => Rig.Pose[c] * v).ToArray(), (0, t.Position.X, 1f), (0, t.End.X, -1f), (1, t.Position.Y, 1f), (1, t.End.Y, -1f)))
                .Where(q => q != null).SelectMany(q => q).Select(v => v.Z).DefaultIfEmpty(t.Position.Z - Gap).Max();
            wrist.Z += t.Position.Z - Gap - near;
            float size = HandMake.Size(F, side);
            Vector3 heel = wrist + Rig.Pose[c].Basis.Orthonormalized() * new Vector3(0f, (HandMake.Knuckles - KnuckleRow) * size, HandMake.Half * size);
            if (heel.Z < t.Position.Z || wrist.Z > t.End.Z) return null;
        }
        return (wrist, pole, laid, shape);
    }

    /// <summary>How far a hand lying flat on a top may bend at the wrist from its forearm sloping onto it, radians: further, the rest fails (owner: the hand tips off it).</summary>
    const float WristBend = 15f * MathF.PI / 180f;

    /// <summary>The knuckle row of a curled hand, at size 1, m: the palm short of it lies on the top; it turns over the end with the fingers.</summary>
    const float KnuckleRow = 0.02f;

    /// <summary>How far a forearm may slope down from the elbow onto a top it rests on, radians: a real armrest sits a little below the elbow; steeper, the arm hangs onto it.</summary>
    const float RestSlope = 30f * MathF.PI / 180f;

    /// <summary>
    /// Whether an arm as posed sits as a person would (owner, 14 Dec, "this is bad": elbows splayed out at shoulder height, hands
    /// hunched together in front of the belly): the upper arm within <see cref="MostLift"/> of hanging straight down, and the wrist
    /// no nearer the body's middle than <see cref="Apart"/> of its hip joint's way out.
    /// </summary>
    bool Comfortable(int side)
    {
        Transform3D inv = Rig.Pose[Index("body")].AffineInverse();
        float s = side == 0 ? -1f : 1f;
        return (At($"arm{side}l") - At($"arm{side}u")).Normalized().Dot(Vector3.Down) >= MathF.Cos(MostLift)
            && s * (inv * WristAt(side)).X >= Apart * s * (inv * At($"leg{side}u")).X;
    }

    /// <summary>How far an upper arm may come up from hanging straight down, radians: further, the elbow splays up and out toward shoulder height.</summary>
    const float MostLift = 45f * MathF.PI / 180f;

    /// <summary>
    /// How far out to the side an elbow bends for a hand on the thigh, against down and back each 1, in the order tried (the first that
    /// clears the torso and what it wears: a tool belt's pouch at the hip, coordinator, 14 Dec): more, it splays akimbo and the hands
    /// turn in to meet. Each step takes the wrist out an eighth of the thigh's radius more across it.
    /// </summary>
    static readonly float[] ElbowOut = { 0.6f, 0.9f, 1.2f, 1.6f, 2f, 2.6f, 3.4f, 4.5f };

    /// <summary>How near the body's middle a seated wrist may come, in shares of its hip joint's way out: nearer, the hands hunch together in front of the body.</summary>
    const float Apart = 0.75f;

    /// <summary>How much of the arm's reach a wrist on the thigh may take (beyond, the next pose), and a hanging arm takes (kept off straight, so its elbow has a way to bend).</summary>
    const float Reachable = 0.95f;

    /// <summary>The clearance an elbow and a forearm keep from the padded torso, beyond their own radius, m.</summary>
    const float Clear = 0.01f;

    /// <summary>
    /// The elbow and wrist of an arm resting on a top, an armrest's or a desk's (PLANNING, 14 Dec): the elbow on the top, its underside
    /// <see cref="Gap"/> over it, where the upper arm hanging from the shoulder reaches it: across, out to the side of the shoulder
    /// as far as clears the torso (<see cref="Wide"/>) and kept on the top; along, ahead of the shoulder by what of the upper arm's
    /// length the drop to the top and that sideways step leave; on the top, or level with it just short of its near edge (a desk's
    /// edge ahead of the elbow); a top lower than the hanging elbow, the elbow hangs. Where that elbow is nearer the torso than clears
    /// it, it comes forward and up round the shoulder, no further than <see cref="MostLift"/>, till the upper arm clears it. The forearm lies along the top from there,
    /// straight ahead, the wrist one forearm's length on. Null where the arm can't reach the top
    /// so (too high, too far aside, too near the torso to clear it, the hand past its far end, the wrist short of its near edge):
    /// that arm rests in the lap.
    /// </summary>
    (Vector3 Elbow, Vector3 Wrist, bool Curl)? OnTop(int side, Aabb top)
    {
        float a = F.UpperArmOf(side), b = F.ForearmOf(side), s = side == 0 ? -1f : 1f, ru = UpperRadius(side), rf = ForeRadius(side);
        Vector3 shoulder = At($"arm{side}u");
        float y = top.End.Y + Gap + MathF.Max(ru, rf), dy = shoulder.Y - y;
        if (dy <= 0f) return null;
        Transform3D torso = Rig.Pose[Index("body")];
        Vector3 there = torso.AffineInverse() * new Vector3(shoulder.X, y, shoulder.Z);
        float clear = (torso * (there with { X = s * (Wide(side, there.Y - ru, there.Y + ru) + ru + Clear) })).X;
        float inset = MathF.Min(ru, top.Size.X / 2f);
        float x = Math.Clamp(s * MathF.Max(s * shoulder.X, s * clear), top.Position.X + inset, top.End.X - inset);
        float down = a * a - (x - shoulder.X) * (x - shoulder.X);
        if (down < 0f) return null;
        // (A top lower than the elbow hangs: the elbow hangs, the forearm sloping down onto it.) Kept on a top nearer the torso than
        // clears it, the elbow comes forward and up round the shoulder, in sixteenths from there to MostLift, till the upper arm
        // clears the torso coming over the top (coordinator, 14 Dec: a big coat against an armrest; the top may touch the coat).
        float hang = MathF.Min(dy, MathF.Sqrt(down)), highest = a * MathF.Cos(MostLift);
        if (hang < highest) return null;
        // (The open hand's length, and where a curled hand's fingers fold down: its knuckles.)
        float size = HandMake.Size(F, side), hand = HandMake.Extent(HandShape.Open).hi.Y * size, knuckles = HandMake.Knuckles * size;
        Vector3? cleared = null;
        bool curl = false;
        for (int k = 0; k <= Raises && cleared == null; k++)
        {
            dy = Mathf.Lerp(hang, highest, k / (float)Raises);
            var at = new Vector3(x, shoulder.Y - dy, shoulder.Z - MathF.Sqrt(MathF.Max(0f, down - dy * dy)));
            // Back, the upper arm swinging back round the shoulder and the elbow rising (never lower than it was: back of the
            // shoulder by at least as much as it was ahead), no further than MostLift: as far as lays the whole open hand on the top,
            // its fingers short of its far end; else its palm, the fingers folded down over the end (coordinator, 14 Dec); else none.
            curl = false;
            foreach (float reach in new[] { hand, knuckles - Gap })
            {
                float need = top.Position.Z + reach + b - shoulder.Z;
                if (need <= at.Z - shoulder.Z) break;
                float dz = MathF.Max(need, MathF.Sqrt(MathF.Max(0f, down - dy * dy)));
                if (down - dz * dz >= highest * highest) { at = new Vector3(x, shoulder.Y - MathF.Sqrt(down - dz * dz), shoulder.Z + dz); break; }
                if (curl) { at = default; break; }
                curl = true;
            }
            if (at != default && (s * x >= s * clear || Clears(side, shoulder, at))) cleared = at;
        }
        if (cleared is not Vector3 elbow) return null;
        float y0 = top.End.Y + Gap + rf, drop = elbow.Y - y0;
        if (drop >= b) return null;
        // (Curled, the fingers' inner face Gap ahead of the top's end; open, the forearm laid straight ahead along the top.)
        var wrist = new Vector3(x, y0, curl ? top.Position.Z - Gap + knuckles : elbow.Z - MathF.Sqrt(b * b - drop * drop));
        // (The whole open hand, or the curled hand's palm, lies on the top, the wrist on it.)
        if (!curl && wrist.Z - hand < top.Position.Z || wrist.Z > top.End.Z - inset || shoulder.DistanceTo(wrist) > a + b) return null;
        return (elbow, wrist, curl);
    }

    /// <summary>How many steps an elbow on a top comes up round the shoulder at most to clear the torso (<see cref="OnTop"/>).</summary>
    const int Raises = 16;

    /// <summary>
    /// Whether an upper arm from the shoulder to an elbow (the body's frame) clears the drawn torso: at points along it from where its sleeve leaves the shoulder's joint (<see cref="Shoulder"/>) to the elbow, each out
    /// past the torso beside it, or ahead of its front, by the arm's radius and <see cref="Clear"/>.
    /// </summary>
    bool Clears(int side, Vector3 shoulder, Vector3 elbow)
    {
        Transform3D inv = Rig.Pose[Index("body")].AffineInverse();
        Vector3 s0 = inv * shoulder, e = inv * elbow;
        float a = F.UpperArmOf(side), ru = UpperRadius(side), sphere = Shoulder(side), sign = side == 0 ? -1f : 1f;
        float from = MathF.Min(1f, MathF.Sqrt(MathF.Max(0f, sphere * sphere - ru * ru)) / a);
        for (int n = 0; n < 4; n++)
        {
            Vector3 p = s0.Lerp(e, Mathf.Lerp(from, 1f, n / 3f));
            if (sign * p.X < Wide(side, p.Y - ru, p.Y + ru, p.Z + ru + Clear) + ru + Clear
                && p.Z > Front(p.Y - ru, p.Y + ru, float.NegativeInfinity, float.PositiveInfinity) - ru - Clear) return false;
        }
        return true;
    }

    /// <summary>
    /// The wrist of a hand lying flat on its thigh, and the way its palm faces, down onto the thigh's top (<see cref="Poses"/> (2),
    /// coordinator, 14 Dec: "a hand in the thigh pose lies on the thigh's top surface"): on the thigh's crest, on its front half: at mid-thigh or as much further toward the knee as takes it ahead of the drawn torso's
    /// front over the hand (<see cref="Front"/>) by the forearm's radius and <see cref="Clear"/>, never so far the fingers pass the
    /// knee; the hand <see cref="Gap"/> over the thigh (lifted or lowered onto it by <see cref="Above"/>). Null where that is beyond
    /// <see cref="Reachable"/> of the arm's length.
    /// </summary>
    (Vector3 Wrist, Vector3 Palm)? Thigh(int side)
    {
        Transform3D[] p = Rig.Pose;
        int u = Index($"leg{side}u"), l = Index($"leg{side}l"), body = Index("body");
        Vector3 hip = p[u].Origin, knee = p[l].Origin, up = p[u].Basis.Z.Normalized();
        // (The open hand lying flat, palm down: its palm's side under the wrist.)
        var (_, hand) = HandMake.Box(HandShape.Open, side == 0, HandMake.Size(F, side));
        float low = hand.Z, rf = ForeRadius(side), half = Radius($"hand{side}") + rf;
        Vector3 On(float t) => hip.Lerp(knee, t) + up * (ThighTop(side, t) + low + Gap);
        Transform3D inv = p[body].AffineInverse();
        // How far behind the torso's front over the hand (less the forearm and Clear) the wrist is, at mid-thigh and at the knee; it goes along to where that is none.
        float Behind(float t)
        {
            Vector3 w = inv * On(t);
            return w.Z - (Front(w.Y - low - rf, w.Y + half, w.X - half, w.X + half) - rf - Clear);
        }
        float mid = Behind(0.5f), end = Behind(1f), along = mid <= 0f ? 0.5f : mid - end > 1e-4f ? MathF.Min(1f, 0.5f + 0.5f * mid / (mid - end)) : 1f;
        Vector3 at = On(MathF.Min(along, MathF.Max(0.5f, 1f - hand.Y / F.UpperLeg)));
        return At($"arm{side}u").DistanceTo(at) > Reachable * (F.UpperArmOf(side) + F.ForearmOf(side)) ? null : (at, -up);
    }

    /// <summary>
    /// An arm hanging at its side (owner, 14 Dec, "good": arms hanging straight down, hands beside the thighs), <see cref="Poses"/>
    /// (3): the wrist <see cref="Reachable"/> of the arm's length from the shoulder, out past the drawn torso by the arm's radius and
    /// <see cref="Clear"/> and the hand past the thigh and the dress riding it by <see cref="Gap"/>, palm toward the thigh, the elbow
    /// toward the side; straight down, or where a part of the seat no higher than the hips (its pan) lies under the hand, swung
    /// forward till the hand hangs just over the front edge of it, Gap off. An armrest under it blocks it: the arm hangs into it and
    /// the pose fails (<see cref="ArmIn"/>).
    /// </summary>
    (Vector3 Wrist, Vector3 Pole, Vector3 Palm, HandShape Shape) Hanging(int side, Aabb[] seat)
    {
        Transform3D torso = Rig.Pose[Index("body")], inv = torso.AffineInverse();
        float s = side == 0 ? -1f : 1f, reach = Reachable * (F.UpperArmOf(side) + F.ForearmOf(side));
        Vector3 shoulder = At($"arm{side}u"), outward = torso.Basis.X.Normalized() * s, palm = -outward, wrist = shoulder + Vector3.Down * reach;
        Reach(Rig, side, wrist, outward, palm, HandShape.Open);
        var hand = HandPoints(side).Select(v => v - wrist).Distinct().DefaultIfEmpty(Vector3.Zero).ToList();
        float inner = hand.Max(h => -s * h.X), outer = hand.Max(h => s * h.X), low = -hand.Min(h => h.Y), back = hand.Max(h => h.Z), ahead = -hand.Min(h => h.Z), length = hand.Max(h => h.Length());
        // Out past the torso beside the arm, and the thigh beside the hand.
        Vector3 ts = inv * shoulder;
        float body = (torso * new Vector3(s * (Wide(side, ts.Y - reach - low, ts.Y) + MathF.Max(UpperRadius(side), inner) + Clear), ts.Y, ts.Z)).X;
        float thigh = Triangles(new[] { $"leg{side}u" }).SelectMany(t => t).Where(v => MathF.Abs(v.Z - wrist.Z) < length && v.Y > wrist.Y - low - Gap)
            .Select(v => s * v.X + inner + Gap).DefaultIfEmpty(0f).Max();
        float x = s * MathF.Max(MathF.Max(s * shoulder.X, s * body), thigh);
        // Beside, never over, a part standing above the hips that the hanging hand would meet (an armrest, a bench's end arm): out
        // past its outer face (coordinator, 14 Dec: the arm hangs straight down beside the end arm), the nearest first.
        float hips = At($"leg{side}u").Y; // (the hip joint: the torso's own origin stands higher, over an end arm's top on a padded body)
        foreach (Aabb b in seat.Where(b => b.End.Y > hips && b.Position.Y < shoulder.Y && b.End.Y > shoulder.Y - reach - low && b.Position.Z < shoulder.Z + back && b.End.Z > shoulder.Z - ahead).OrderBy(b => s * (side == 0 ? b.Position.X : b.End.X)))
            if (b.Position.X < MathF.Max(x - s * inner, x + s * outer) + Gap && b.End.X > MathF.Min(x - s * inner, x + s * outer) - Gap)
                x = s * (s * (side == 0 ? b.Position.X : b.End.X) + inner + Gap);
        float dx = x - shoulder.X;
        // Forward of every part of the seat no higher than the hips (its pan) under the elbow that the hand hanging there would reach.
        float z = seat.Where(b => b.End.Y <= hips && b.End.Y < shoulder.Y - F.UpperArmOf(side) && b.End.Y > wrist.Y - low && b.Position.X < MathF.Max(x - s * inner, x + s * outer) && b.End.X > MathF.Min(x - s * inner, x + s * outer) && b.Position.Z < shoulder.Z + back && b.End.Z > shoulder.Z - ahead)
            .Select(b => b.Position.Z - Gap - back).Append(shoulder.Z).Min(), dz = z - shoulder.Z;
        wrist = new Vector3(x, shoulder.Y - MathF.Sqrt(MathF.Max(0f, reach * reach - dx * dx - dz * dz)), z);
        return (wrist, outward, palm, HandShape.Open);
    }

    /// <summary>
    /// How far the lowest of the hand (and the <paramref name="forearm"/>), as posed, lies over what it rests on, measured straight
    /// down, m (negative: sunk into it): over a <paramref name="top"/> (an armrest's, a desk's), the top over its footprint; none, its
    /// own thigh, the dress riding it and the torso's lying over it and all, by rays straight up and down through each one's points to the other's surface. Null
    /// where none of it is over that. A resting hand is put at <see cref="Gap"/> by it, one lift; SeatedTest checks it there.
    /// </summary>
    public float? Above(int side, Aabb? top, bool forearm = false)
    {
        Transform3D[] p = Rig.Pose;
        List<(Vector3[] Tri, Aabb Box)> Posed(IEnumerable<int> pieces, List<Vector3[]>[] of = null) =>
            pieces.Where(i => i >= 0).SelectMany(i => (of ?? _drawn)[i].Select(t => t.Select(v => p[i] * v).ToArray())).Select(t => (t, Bounds(t))).ToList();
        var arm = Posed(forearm ? Hands(Rig, side).Append(Index($"arm{side}l")) : Hands(Rig, side));
        float? least = null;
        void Least(float d) => least = MathF.Min(least ?? d, d);
        if (top is Aabb r)
        {
            foreach (var (tri, _) in arm)
                if (Lowest(tri, r) is float low) Least(low - r.End.Y);
            return least;
        }
        var thigh = Posed(new[] { Index($"leg{side}u") });
        // And the torso's cloth lying over it (an apron, a robe's front): over its footprint and no higher than its top (not the belly).
        Aabb lap = Bounds(thigh.SelectMany(q => q.Tri));
        thigh.AddRange(Posed(new[] { Index("body") }, _cloth).Where(q => q.Box.End.Y <= lap.End.Y && q.Box.Intersects(lap)));
        bool Over(Vector3 v, Aabb box) => v.X >= box.Position.X && v.X <= box.End.X && v.Z >= box.Position.Z && v.Z <= box.End.Z;
        // A point of one and the other's surface straight over or under it, within Reach (sign: the arm over the thigh).
        void Rays(List<(Vector3[] Tri, Aabb Box)> from, List<(Vector3[] Tri, Aabb Box)> to, float sign)
        {
            foreach (Vector3 v in from.SelectMany(q => q.Tri))
                foreach (var (tri, box) in to)
                    if (Over(v, box) && Crossing(v + Vector3.Down * Ray, v + Vector3.Up * Ray, tri) is float f)
                        Least(sign * (Ray - 2f * Ray * f));
        }
        Rays(arm, thigh, 1f);
        Rays(thigh, arm, -1f);
        // And where an edge of one passes over an edge of the other (a thigh drawn from its two ends' rings has no point under a
        // hand lying across its crest).
        foreach (var (a, ab) in arm)
            foreach (var (b, bb) in thigh)
                if (ab.Position.X <= bb.End.X && bb.Position.X <= ab.End.X && ab.Position.Z <= bb.End.Z && bb.Position.Z <= ab.End.Z)
                    for (int i = 0; i < 3; i++)
                        for (int j = 0; j < 3; j++)
                            if (Crossed(a[i], a[(i + 1) % 3], b[j], b[(j + 1) % 3]) is float h && MathF.Abs(h) <= Ray) Least(h);
        return least;
    }

    /// <summary>How far one edge lies over another where they cross, seen from straight above, m; null where they don't.</summary>
    static float? Crossed(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1)
    {
        float rx = a1.X - a0.X, rz = a1.Z - a0.Z, sx = b1.X - b0.X, sz = b1.Z - b0.Z, d = rx * sz - rz * sx;
        if (MathF.Abs(d) < 1e-12f) return null;
        float qx = b0.X - a0.X, qz = b0.Z - a0.Z, t = (qx * sz - qz * sx) / d, u = (qx * rz - qz * rx) / d;
        return t < 0f || t > 1f || u < 0f || u > 1f ? null : a0.Lerp(a1, t).Y - b0.Lerp(b1, u).Y;
    }

    /// <summary>
    /// How far a seated hand's palm, as posed, lies over what it rests on (<see cref="Above"/>): the nearer under it of
    /// <paramref name="pose"/>'s rest and its thigh; infinity where neither is under it; null where it doesn't rest (palm not down: it hangs).
    /// </summary>
    public float? Lying(int side, SitPose pose)
    {
        if (Rig.Pose[Hands(Rig, side).First()].Basis.Z.Normalized().Dot(Vector3.Down) < 0.5f) return null;
        float? top = (side == 0 ? pose.Rest0 : pose.Rest1) is Aabb r ? Above(side, r) : null, thigh = Above(side, null);
        return top is float t && thigh is float h ? MathF.Min(t, h) : top ?? thigh ?? float.PositiveInfinity;
    }

    /// <summary>How far up and down from a point <see cref="Above"/> looks for the surface under or over it, m.</summary>
    const float Ray = 0.2f;

    /// <summary>Where the wrist is, as posed: the forearm's far end.</summary>
    Vector3 WristAt(int side) => Rig.Pose[Index($"arm{side}l")] * new Vector3(0f, F.ForearmOf(side), 0f);

    /// <summary>The hand's points as posed (every hand shape; the rig folds those it doesn't show into the wrist).</summary>
    IEnumerable<Vector3> HandPoints(int side) => Hands(Rig, side).SelectMany(h => _drawn[h].SelectMany(t => t).Select(v => Rig.Pose[h] * v));

    /// <summary>The drawn radius of a limb piece round its bone (its sleeve or trouser leg, padding and all; not the dress riding it), m.</summary>
    float Radius(string piece) => _radius.TryGetValue(piece, out float r) ? r
        : _radius[piece] = Index(piece) is int i and >= 0 ? _bare[i].SelectMany(t => t).Select(v => new Vector2(v.X, v.Z).Length()).DefaultIfEmpty(0f).Max() : 0f;
    readonly Dictionary<string, float> _radius = new();


    /// <summary>The drawn torso's points (its body piece: torso, coat, pack) in its own frame, each once.</summary>
    Vector3[] Torso => _torso ??= _drawn[Index("body")].SelectMany(t => t).Distinct().ToArray();
    Vector3[] _torso;

    /// <summary>How far out toward a side the drawn torso reaches between two heights, no further back than <paramref name="back"/> (its frame), m.</summary>
    float Wide(int side, float y0, float y1, float back = float.PositiveInfinity) =>
        Torso.Where(v => v.Y >= y0 && v.Y <= y1 && v.Z <= back).Select(v => side == 0 ? -v.X : v.X).DefaultIfEmpty(0f).Max();

    /// <summary>How far forward (its least z) the drawn torso reaches between two heights and two sides (its frame); infinity where nothing is.</summary>
    float Front(float y0, float y1, float x0, float x1) =>
        Torso.Where(v => v.Y >= y0 && v.Y <= y1 && v.X >= x0 && v.X <= x1).Select(v => v.Z).DefaultIfEmpty(float.PositiveInfinity).Min();
    float UpperRadius(int side) => Radius($"arm{side}u");
    float ForeRadius(int side) => Radius($"arm{side}l");

    /// <summary>
    /// The seat pose with what the forearms rest on: for each arm, the highest part of the seat (or of what stands by it) above its
    /// pan and below the shoulder that the elbow rests on (<see cref="OnTop"/>: an armrest, a desk's top), the arm so laid in no
    /// part of it; none, and the hand rests in the lap.
    /// </summary>
    public SitPose Rested(float drop, SitPose pose, IReadOnlyList<Aabb> seat)
    {
        pose = pose with { Rest0 = null, Rest1 = null };
        Pose(drop, pose);
        Aabb? Rest(int side)
        {
            Vector3 shoulder = At($"arm{side}u");
            // (As in the lap, a way whose arm would lie in a part of the seat is passed over.)
            bool Clear(Aabb b)
            {
                if (OnTop(side, b) is not var (elbow, wrist, curl)) return false;
                Reach(Rig, side, wrist, elbow - shoulder, Vector3.Down, curl ? HandShape.Curl : HandShape.Open);
                return !ArmIn(side, seat);
            }
            return seat.Where(b => b.End.Y > drop + 0.05f && b.End.Y < shoulder.Y).OrderByDescending(b => b.End.Y)
                .Where(Clear).Select(b => (Aabb?)b).FirstOrDefault();
        }
        return pose with { Rest0 = Rest(0), Rest1 = Rest(1) };
    }

    /// <summary>Whether an arm as posed passes into any of the boxes.</summary>
    bool ArmIn(int side, IReadOnlyList<Aabb> boxes) => ArmTriangles(side).Any(a => boxes.Any(box => Into(a.Tri, box)));

    /// <summary>An arm's triangles as posed: the upper arm, the forearm and the hand.</summary>
    List<(int Piece, Vector3[] Tri)> ArmTriangles(int side)
    {
        var all = new List<(int, Vector3[])>();
        foreach (int i in Hands(Rig, side).Append(Index($"arm{side}u")).Append(Index($"arm{side}l")).Where(i => i >= 0))
            foreach (Vector3[] tri in _drawn[i]) all.Add((i, tri.Select(v => Rig.Pose[i] * v).ToArray()));
        return all;
    }

    /// <summary>
    /// What of the body an arm, as posed, passes into: its torso and its legs (where, in the piece it passes into, and how far from
    /// the shoulder's joint). Only a pair the rig joins is spared, and only at the joint: the upper arm and the torso where they meet
    /// inside <see cref="Shoulder"/>. Everything else counts wherever it meets: a forearm or hand into the belly or a thigh, an arm
    /// into a leg. None, for a body that sits: the body never passes through itself.
    /// </summary>
    public List<(string Piece, string By, Vector3 At, float FromJoint)> Touching(int side)
    {
        var names = Rig.Layout.Pieces;
        var arm = ArmTriangles(side);
        if (arm.Count == 0) return new();
        Aabb reach = Bounds(arm.SelectMany(t => t.Tri)).Grow(0.01f);
        var hit = new List<(string, string, Vector3, float)>();
        Vector3 joint = At($"arm{side}u");
        int upper = Index($"arm{side}u");
        float shoulder = Shoulder(side);
        foreach (string piece in new[] { "body", "leg0u", "leg1u", "leg0l", "leg1l", "leg0f", "leg1f" })
        {
            int i = Index(piece);
            if (i < 0) continue;
            var near = (piece == "body" ? Triangles(new[] { piece }) : _drawn[i].Select(tri => tri.Select(v => Rig.Pose[i] * v).ToArray()))
                .Select(tri => (Tri: tri, Box: Bounds(tri))).Where(x => x.Box.Intersects(reach)).ToList();
            foreach (var (by, a) in arm)
            {
                Aabb box = Bounds(a);
                float join = by == upper && piece == "body" ? shoulder : 0f;
                if (near.Where(b => box.Intersects(b.Box)).Select(b => Meet(a, b.Tri, at => at.DistanceTo(joint) > join)).FirstOrDefault(m => m != null) is Vector3 at)
                {
                    hit.Add((piece, names[by].Name, Rig.Pose[i].AffineInverse() * at, at.DistanceTo(joint)));
                    break;
                }
            }
        }
        return hit;
    }

    /// <summary>
    /// Where the body's dress passes into its body, as posed, or null (owner, 14 Dec: dress is pieces that ride the bones, and none
    /// passes into the body): each piece's dress (<see cref="Prim.Cloth"/>) against the torso, the head and the legs, each but its
    /// own piece (the arms are <see cref="Touching"/>'s), but where the rig joins the two at a hip, a knee or the neck, inside that joint's hinge
    /// (<see cref="Hinge"/>), as the upper arm and torso may meet inside the shoulder's sphere. Dress against dress is not counted:
    /// across a joint it laps, as cloth does in a crease.
    /// </summary>
    /// <returns>The dressed piece, the piece it passes into, where in that one's frame, how far from the joint's axis (infinity if they aren't joined), and that joint's hinge.</returns>
    public (string Dress, string Into, Vector3 At, float FromJoint, float Hinge)? DressInBody()
    {
        var names = Rig.Layout.Pieces;
        string[] body = BodyPieces;
        foreach (string dressed in body)
        {
            int d = Index(dressed);
            if (_cloth[d].Count == 0) continue;
            var dress = Posed(_cloth, new[] { dressed }).Select(t => (Tri: t, Box: Bounds(t))).ToList();
            Aabb all = Bounds(dress.SelectMany(x => x.Tri));
            foreach (string into in body.Where(n => n != dressed && (n is "body" or "head" || n.StartsWith("leg"))))
            {
                int i = Index(into);
                // Joined at a hip, a knee or the neck: about the joint's sideways axis, the lower piece's.
                string joint = Joint(dressed, into);
                Transform3D axis = joint != null ? Rig.Pose[Index(joint)].Orthonormalized().AffineInverse() : default;
                float hinge = joint != null ? Hinge(joint) : 0f;
                float Off(Vector3 at) => joint == null ? float.PositiveInfinity : (axis * at) is var l ? new Vector2(l.Y, l.Z).Length() : 0f;
                foreach (Vector3[] tri in Posed(_bare, new[] { into }))
                {
                    Aabb box = Bounds(tri);
                    if (!box.Intersects(all)) continue;
                    foreach (var x in dress)
                        if (box.Intersects(x.Box) && Meet(x.Tri, tri, at => Off(at) > hinge) is Vector3 at)
                            return (dressed, into, Rig.Pose[i].AffineInverse() * at, Off(at), hinge);
                }
            }
        }
        return null;
    }


    /// <summary>The piece whose joint joins two pieces (a thigh's or the head's to the torso, a shin's to its thigh), or null.</summary>
    internal static string Joint(string a, string b) =>
        a == "body" && b is "leg0u" or "leg1u" or "head" ? b : b == "body" && a is "leg0u" or "leg1u" or "head" ? a
        : a.Length == 5 && b.Length == 5 && a.StartsWith("leg") && b.StartsWith("leg") && a[3] == b[3] && (a[4], b[4]) is ('u', 'l') or ('l', 'u') ? $"leg{a[3]}l" : null;

    /// <summary>
    /// How far from a joint's sideways axis the two pieces it joins may meet as posed, m (their crease): a hip's (the torso and a
    /// thigh) or a knee's (a thigh and its shin), named by the lower piece; or the neck's (the torso and the head, named "head").
    /// Two pieces standing a and b out from the axis (<see cref="Depths"/>), bent <see cref="Bend"/> from straight, cross where the
    /// back of one meets the back of the other: at a right angle or less no further from it than √(a² + b²); bent further, that
    /// corner moves out to √(a² + b² − 2ab·cos bend) / sin bend (coordinator, 14 Dec: the crease of the bend each pose makes).
    /// </summary>
    public float Hinge(string child)
    {
        var (a, b) = Depths(child);
        float bend = Bend(child);
        return bend <= MathF.PI / 2f ? MathF.Sqrt(a * a + b * b) : MathF.Sqrt(a * a + b * b - 2f * a * b * MathF.Cos(bend)) / MathF.Sin(bend);
    }

    /// <summary>
    /// How far the two pieces a joint joins stand out from its axis, m (<see cref="Hinge"/>): a hip's or a knee's, each a leg's depth
    /// round its bone (dress and all), the torso's its reach from the axis from its underside up. The neck doesn't bend so: the
    /// drawn neck's own reach from the axis (its base's sphere, <see cref="HumanBody.Neck"/>) and <see cref="Gap"/>, as the
    /// shoulder's sphere is the sleeve's (<see cref="Shoulder"/>), and nothing of the head; a collar is kept off the jaw and chin.
    /// </summary>
    public (float A, float B) Depths(string child)
    {
        if (_depths.TryGetValue(child, out var known)) return known;
        if (child == "head") return _depths[child] = HumanBody.Neck(F) is var (at, r) ? (new Vector2(at.Y, at.Z).Length() + r + Gap, 0f) : (0f, 0f);
        string parent = Parent(child);
        int c = Index(child), p = Index(parent);
        IEnumerable<Vector3> Verts(int piece) => _drawn[piece].SelectMany(t => t);
        float b = Verts(c).Max(v => MathF.Abs(v.Z)), a = Verts(p).Max(v => MathF.Abs(v.Z));
        if (parent == "body")
        {
            Vector3 joint = Rig.Pose[p].AffineInverse() * Rig.Pose[c].Origin;
            a = Verts(p).Where(v => v.Y <= joint.Y + b && (v.X < 0f) == (child[3] == '0'))
                .Select(v => new Vector2(v.Y - joint.Y, v.Z - joint.Z).Length()).DefaultIfEmpty(0f).Max();
        }
        return _depths[child] = (a, b);
    }
    readonly Dictionary<string, (float, float)> _depths = new();

    /// <summary>How far a joint is bent from straight as posed, radians: the lower piece's bone against the way the upper one runs on into it (down from the hips to a thigh).</summary>
    public float Bend(string child)
    {
        Vector3 on = Rig.Pose[Index(Parent(child))].Basis.Y * (child is "leg0u" or "leg1u" ? -1f : 1f);
        return on.AngleTo(Rig.Pose[Index(child)].Basis.Y);
    }

    static string Parent(string child) => child is "leg0u" or "leg1u" or "head" ? "body" : $"leg{child[3]}u";

    static Aabb Bounds(IEnumerable<Vector3> points)
    {
        Vector3 lo = Vector3.Inf, hi = -Vector3.Inf;
        foreach (Vector3 v in points) { lo = lo.Min(v); hi = hi.Max(v); }
        return new Aabb(lo, hi - lo);
    }

    static Aabb Bounds(Vector3[] tri) => new(tri[0].Min(tri[1]).Min(tri[2]), tri[0].Max(tri[1]).Max(tri[2]) - tri[0].Min(tri[1]).Min(tri[2]));

    /// <summary>
    /// The sphere round the shoulder's joint inside which the upper arm and the torso, the pair the rig joins there, may meet: the
    /// seam where the sleeve of an arm hanging <see cref="ArmHang"/> out from the torso meets its side ends its sleeve's radius over
    /// sin(ArmHang / 2) from the joint, this body's own, m.
    /// </summary>
    public float Shoulder(int side) => UpperRadius(side) / MathF.Sin(ArmHang / 2f);

    /// <summary>How far out from the torso a naturally hanging arm hangs, radians (PLANNING, 14 Dec, ruling (ii): the sleeve meeting the coat's side along that seam is an arm resting against a body, not clipping).</summary>
    const float ArmHang = 25f * MathF.PI / 180f;

    /// <summary>Where two triangles pass into each other (an edge of one crosses the other) where it <paramref name="counts"/>, or null.</summary>
    static Vector3? Meet(Vector3[] a, Vector3[] b, Func<Vector3, bool> counts)
    {
        Vector3? Counts(Vector3 from, Vector3 to, Vector3[] tri) => Crossing(from, to, tri) is float f && from.Lerp(to, f) is var at && counts(at) ? at : null;
        for (int k = 0; k < 3; k++)
            if ((Counts(a[k], a[(k + 1) % 3], b) ?? Counts(b[k], b[(k + 1) % 3], a)) is Vector3 at) return at;
        return null;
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
    /// Re-reaches an arm (0 left, 1 right) from its shoulder to a wrist, the elbow toward <paramref name="pole"/>; the hand at the
    /// wrist, its palm (+Z, <see cref="HandMake"/>) facing <paramref name="palm"/> and its fingers on the way the forearm points, in
    /// the palm's plane (bent at the wrist as much as that takes), its thumb in that plane too; no palm given (a grip), the hand goes
    /// with the forearm as the rig held it.
    /// </summary>
    public static void Reach(HumanRig rig, int side, Vector3 wrist, Vector3 pole, Vector3? palm = null, HandShape? shape = null)
    {
        Transform3D[] p = rig.Pose;
        var names = rig.Layout.Pieces;
        int u = names.FindIndex(q => q.Name == $"arm{side}u"), l = names.FindIndex(q => q.Name == $"arm{side}l"), body = names.FindIndex(q => q.Name == "body");
        if (u < 0 || l < 0 || body < 0) return;
        Figure f = rig.Species.Figure;
        Vector3 shoulder = p[u].Origin, across = p[body].Basis.X;
        (Vector3 elbow, Vector3 at) = LeggedRig.SolveIK(shoulder, wrist, f.UpperArmOf(side), f.ForearmOf(side), pole);
        Transform3D was = p[l];
        p[u] = Geo.Segment(shoulder, elbow, across);
        p[l] = Geo.Segment(elbow, at, across);
        Transform3D carry = p[l] * was.AffineInverse();
        Vector3 z = palm?.Normalized() ?? default, fore = (at - elbow).Normalized(), y = (fore - z * fore.Dot(z)).Normalized();
        // (Every shape's piece: the one shown at its size, the folded ones at theirs.)
        // (A shape asked for is shown, the rest folded away into the wrist, as the rig folds them.)
        int shown = shape is HandShape k ? names.FindIndex(q => q.Name == HandMake.PieceName(k, side)) : -1;
        foreach (int h in Hands(rig, side))
            p[h] = palm == null ? carry * p[h] : new Transform3D(new Basis(y.Cross(z), y, z).Scaled(Vector3.One * (shape == null ? p[h].Basis.X.Length() : h == shown ? 1f : Folded)), at);
    }

    /// <summary>An arm's hand pieces, one a shape (the rig shows one and folds the rest into the wrist).</summary>
    /// <summary>The scale a hand shape not shown is folded to (Rig.Collapsed's).</summary>
    const float Folded = 0.001f;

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
    /// <paramref name="y1"/>), m, with <see cref="Gap"/> to spare: from its triangles, cut to the span and <see cref="Gap"/> round its
    /// sides, top and bottom (so a back wider than the backrest keeps Gap from its edges too, <see cref="Crowds"/>). -infinity where none of it is.
    /// </summary>
    public float Behind(float x0, float x1, float y0, float y1, float rise)
    {
        const float drop = 0.45f;
        Pose(drop, new(rise, 0f));
        // (A tail lies in the crease at the pan's height as seated, Tail: a pan as wide as any seat's under the hips here, and a back
        // far behind it, so it takes the way it takes before a backrest.)
        Tail(new[] { new Aabb(new Vector3(-1f, drop - 0.05f, -1f), new Vector3(2f, 0.05f, 2f)), new Aabb(new Vector3(-1f, drop, 2f), new Vector3(2f, 1f, 0.1f)) });
        float back = float.NegativeInfinity;
        foreach (Vector3[] tri in Triangles())
            if (Clip(tri, (0, x0 - Gap, 1f), (0, x1 + Gap, -1f), (1, drop + y0 - Gap, 1f), (1, drop + y1 + Gap, -1f)) is { } poly) back = MathF.Max(back, poly.Max(v => v.Z));
        return back + Gap;
    }

    /// <summary>
    /// The seat point as posed, in the body's frame: the lowest point of the buttocks (its underside, <see cref="Resting"/>, behind its
    /// hip joints and between them across, where the seat bones are; a wide body's flesh may spill past a pan's sides).
    /// </summary>
    public Vector3 Bottom
    {
        get
        {
            Vector3 a = At("leg0u"), b = At("leg1u");
            return Resting().Select(t => Clip(t, (2, a.Z, 1f), (0, MathF.Min(a.X, b.X), 1f), (0, MathF.Max(a.X, b.X), -1f))).Where(q => q != null).SelectMany(q => q).MinBy(v => v.Y);
        }
    }

    /// <summary>
    /// How far ahead of its hips a seat's front edge may lie for this body, m: as far as the backs of its knees reach, the thighs lying
    /// flat, and the dress riding its shins, less <see cref="Gap"/>, so the shins hang clear of the edge. A deeper seat, the body slides forward on it till they do
    /// (PLANNING, 14 Dec: as a person does on a deep seat; <see cref="Vessels.Vessel.Sitting"/>).
    /// </summary>
    public float Knees => _knees ??= Enumerable.Range(0, 2).Min(side =>
    {
        Pose(0.45f, new(0.09f, 0f));
        return -Triangles(new[] { $"leg{side}l" }).SelectMany(t => t).Max(v => v.Z) - Gap;
    });
    float? _knees;

    /// <summary>
    /// How far behind a seat's front edge its hips must stay, m (owner, 14 Dec: "he not even sitting on the seat anymore"): its hip
    /// joints over the pan, so the buttocks rest on it with the pelvis's own depth of pan under them, from their lowest point
    /// (<see cref="Bottom"/>) forward to the joints. The forward slide for what is behind it (a pack, a tail) stops there
    /// (<see cref="Vessels.Vessel.Sitting"/>); a tail that then clears no way refuses the seat.
    /// </summary>
    public float Perch => _perch ??= Hips();
    float Hips()
    {
        Pose(0.45f, new(0.09f, 0f));
        return -At("leg0u").Z;
    }
    float? _perch;

    /// <summary>
    /// How the body sits on its seat, one rule for every seat and every body, posed on a seat <paramref name="drop"/> m over the
    /// floor under its feet. The thighs lie along the seat and pivot down over its front edge, as little as the feet need to reach
    /// the floor and no more than <see cref="ThighLimit"/>; at each tilt the hips rise until the body's own underside (seat bone
    /// and thighs, from its triangles) rests <see cref="Gap"/> over each part of <paramref name="seat"/> (the boxes whose top is
    /// the seat's, in the body's frame). The hips stay sitting: a tilt that would lift them off the seat (more than <see cref="Gap"/>
    /// over their rise with the thighs flat, the thighs levering on the front edge) is past what the legs can take. Where the feet
    /// can't reach within that, the thighs lie along the seat and the feet hang, swung forward as little as keeps the shins
    /// <see cref="Gap"/> over the pan and out of every part of the seat (<paramref name="parts"/>: its legs and posts too).
    /// </summary>
    public SitPose SitOn(float drop, IReadOnlyList<Aabb> seat, IReadOnlyList<Aabb> parts)
    {
        float rise = 0.09f;
        SitPose Tilted(float tilt)
        {
            for (int i = 0; i < 24; i++)
            {
                Lap(drop, new(rise, tilt));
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
            Lap(drop, pose);
            return Triangles(Soles).SelectMany(v => v).Min(v => v.Y) < 0.0001f;
        }
        // The least tilt that plants the feet: stepped up a degree at a time (the hips' rise over the edge can outrun the knees'
        // fall, so a steeper tilt is not always lower), then halved down to between that step and the one before.
        SitPose sit = Tilted(0f);
        float seated = sit.Rise + Gap;
        const float step = MathF.PI / 180f;
        float planted = float.NaN;
        for (float t = 0f; t <= ThighLimit + 1e-4f && float.IsNaN(planted); t += step)
        {
            SitPose tilted = Tilted(t);
            if (tilted.Rise > seated) break;
            if (Planted(tilted)) planted = t;
        }
        if (planted > 0f) sit = Tilted(Least(planted - step, planted, t => Planted(Tilted(t))));
        else if (float.IsNaN(planted))
        {
            // Hanging: the shins swing forward from the knees as little as keeps them clear of the seat.
            SitPose flat = sit;
            bool Clear(float swing)
            {
                Lap(drop, flat with { Swing = swing });
                foreach (Vector3[] tri in Triangles(Shins))
                {
                    foreach (Aabb box in seat)
                        if (Lowest(tri, box) is float low && low - box.End.Y < Gap) return false;
                    foreach (Aabb box in parts)
                        if (Crowds(tri, box)) return false;
                }
                return true;
            }
            if (!Clear(0f)) sit = flat with { Swing = Least(0f, MathF.PI / 2f, Clear) };
        }
        // The tilt the legs take (no more than the feet need), read back off the pose.
        Lap(drop, sit);
        Vector3 hip = At("leg0u"), knee = At("leg0l");
        return sit with { Tilt = MathF.Asin(Math.Clamp((hip.Y - knee.Y) / (knee - hip).Length(), 0f, 1f)) };
    }

    /// <summary>Whether the body as posed fits among the boxes (in its frame): nothing refuses it (<see cref="Refusal"/>).</summary>
    public bool Fits(IReadOnlyList<Aabb> boxes) => Refusal(boxes) == null;

    /// <summary>
    /// Why the body as posed is refused a seat among the boxes (in its frame), or null: its tail clears no way (<see cref="Tail"/>);
    /// a triangle of its torso, hips, legs, head,
    /// pack or the dress riding them crowds one (<see cref="Crowding"/>); or an arm, in the pose the one order gives it
    /// (<see cref="Rested"/>, else the lap), passes into one or into the body (coordinator, 14 Dec: where no arm pose clears, the
    /// seat is refused).
    /// </summary>
    public string Refusal(IReadOnlyList<Aabb> boxes) =>
        TailBones.Length > 0 && TailClear(TailBones, boxes) is { } tail ? $"no tail pose clears: behind, side, then lap: {(TailWay.StartsWith("blocked") ? TailWay : tail)}"
        : Crowding(boxes) is { Count: > 0 } crowd ? "crowds " + string.Join(", ", crowd.Select(c => $"box {c.Box} by its {c.Piece}"))
        : new[] { 0, 1 }.Where(side => ArmIn(side, boxes) || Touching(side).Count > 0).Select(side => $"no arm pose clears: its arm{side} ({ArmWhy(side)})").FirstOrDefault();

    /// <summary>What of the body as posed, but its arms, crowds the boxes (in its frame, <see cref="Crowds"/>): each box (its index) with the first piece found in it.</summary>
    public List<(int Box, string Piece)> Crowding(IReadOnlyList<Aabb> boxes)
    {
        var tris = BodyPieces.SelectMany(n => Triangles(new[] { n }).Select(t => (Piece: n, Tri: t))).ToList();
        var hit = new List<(int, string)>();
        for (int b = 0; b < boxes.Count; b++)
            if (tris.FirstOrDefault(x => Crowds(x.Tri, boxes[b])) is { Tri: not null } x) hit.Add((b, x.Piece));
        return hit;
    }

    /// <summary>
    /// Whether a triangle of the seated body (its frame) passes into a box, or nearer than <see cref="Gap"/> to it where the box stands
    /// higher than the hips (owner: nothing passes through shapes; coordinator, 14 Dec: a desk's apron over the knees keeps Gap as
    /// the seat does): by separating axes, touching not passing in. A box no higher than the hips, the pan the body sits on, keeps it
    /// off by the hips' rise (<see cref="SitOn"/>). (Its Gap less a hundredth of a millimetre, the float's own slack, so a
    /// stand-off made Gap exactly, a backrest's, is not read as nearer.)
    /// </summary>
    bool Crowds(Vector3[] tri, Aabb box) => Into(tri, box.End.Y > _pelvis.Y ? box.Grow(Gap - 1e-5f) : box);

    /// <summary>The arms and every hand shape (<see cref="Arms"/>); the rest is <see cref="BodyPieces"/>.</summary>
    public string[] ArmPieces => _armPieces ??= new[] { 0, 1 }.SelectMany(side => Hands(Rig, side).Append(Index($"arm{side}u")).Append(Index($"arm{side}l")))
        .Where(i => i >= 0).Select(i => Rig.Layout.Pieces[i].Name).ToArray();
    /// <summary>Every piece but the arms and hands.</summary>
    public string[] BodyPieces => _bodyPieces ??= Rig.Layout.Pieces.Select(q => q.Name).Except(ArmPieces).ToArray();
    string[] _armPieces, _bodyPieces;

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
