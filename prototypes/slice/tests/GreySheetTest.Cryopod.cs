using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Player;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The cryopod's greyed look (F8; owner, 25 Nov: "the cryopod we start the game in, reused"; 15 Dec: it heals you slowly as you stand in it):
/// as it stands shut and working, open (its lid slid round behind its port flank) and shut and dead (frosted), beside the sleeper, the
/// teleporter and a bed for scale; then each with the sleeper's body standing in it, and the fit in numbers.
/// </summary>
public partial class GreySheetTest
{
    /// <summary>The cryopod's states: shut and working, open, and shut and dead (its other mode).</summary>
    static readonly (string Name, BlockFlags Flags)[] PodStates = { ("shut", BlockFlags.None), ("open", BlockFlags.Open), ("dead", BlockFlags.Alt) };

    IEnumerable<int> Cryopod()
    {
        BlockType pod = _cat.Types.Skip(1).First(t => t.IsCryopod);
        var looks = new Ladder("cryopod", PodStates.Select(st => One(pod, 0, caption: $"cryopod {st.Name}", flags: st.Flags)).ToList());
        var scale = new Ladder("for scale", new List<Piece> { One(_cat.Type("teleporter"), 0), One(_cat.Type("bed"), 0) });
        foreach (int x in Sheets("greyed-cryopod", new[] { looks, scale })) yield return x;
        foreach (var (name, flags) in PodStates)
            foreach (int x in Fit(pod, name, flags)) yield return x;
    }

    /// <summary>
    /// The cryopod as it stands (<paramref name="flags"/>: shut, open or dead) on a deck with the sleeper's body (1.8 m) standing in
    /// it, its feet on the middle of the pad (the highest piece under 30 cm, its base) and facing out: a sheet of the front, and of the
    /// side cut away at the body's flank. Only the pieces there as it stands count. Prints and checks, in metres: the least gap from the
    /// body to the pod on each side (left and right as seen from the front, back, front, over the head) and under
    /// the feet (it stands on the pad: none); the step-in sill (the highest piece under 30 cm reaching the mouth); every piece inside
    /// the 1x3x1 at the back of its 1x3x2 box; and how deep any two of the pod's own pieces pass into each other (none may; touching is 0). A gap is the
    /// widest of the separating axes tried between two convex pieces, so the true gap is never less.
    /// </summary>
    IEnumerable<int> Fit(BlockType pod, string state, BlockFlags flags)
    {
        var s = new Structure(_cat) { Name = "Cryopod", Mode = CoreMode.Base };
        for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++) s.Set(new Int3(x, 0, z), Building.Make(s, _iron));
        var (anchor, block) = LivingTest.At(s, pod, new Int3(0, 1, 0), Orientations.Identity, 0);
        block.Flags |= flags;
        s.Set(anchor, block);
        BlockType look = s.LookOf(block);
        string name = $"cryopod {state}";
        N.Vector3 M(N.Vector3 box) => s.PointOf(anchor, block, box) * s.Grid.CellSize;
        var shown = look.Parts.Concat(look.Detail).Where(p => p.Shows(block)).SelectMany(p => p.Pieces ?? new List<Part> { p }).ToList();
        // A recess's window (Relief.Cut) is never drawn: it only cuts the face it lies on.
        var originals = shown.Where(p => !p.Window).ToList();
        var pieces = originals.SelectMany(p => Convex.Of(p.Polygons.Select(g => g.Points.Select(M).ToArray()).ToList())).ToList();
        var windows = shown.Where(p => p.Window).SelectMany(p => p.Polygons)
            .Select(g => (At: g.Points.Select(M).ToArray(), N: N.Vector3.Normalize(M(g.Normal) - M(N.Vector3.Zero)))).ToList();
        // The pod's box: its cells' bounds; its floor, the box's bottom.
        var cells = s.CellsOf(anchor, block).Select(c => new N.Vector3(c.X, c.Y, c.Z) * s.Grid.CellSize).ToList();
        N.Vector3 lo = cells.Aggregate(N.Vector3.Min) - new N.Vector3(0.5f), hi = cells.Aggregate(N.Vector3.Max) + new N.Vector3(0.5f);
        float floor = lo.Y;

        // The pad: the highest piece under 30 cm lying under the middle of its back cells, where a body stands (not the shut lid's rail); the body stands on its middle.
        var low = originals.Select(p => (Lo: N.Vector3.Min(M(p.Min), M(p.Max)), Hi: N.Vector3.Max(M(p.Min), M(p.Max)))).Where(b => b.Hi.Y - floor < 0.3f).ToList();
        N.Vector3 under = (lo + hi) * 0.5f - s.PointOf(anchor, block, look.Front.Value.Normal() * 0.25f) * s.Grid.CellSize + s.PointOf(anchor, block, N.Vector3.Zero) * s.Grid.CellSize;
        var pad = low.Where(b => b.Lo.X < under.X && b.Hi.X > under.X && b.Lo.Z < under.Z && b.Hi.Z > under.Z).OrderByDescending(b => b.Hi.Y).First();
        var spot = (pad.Lo + pad.Hi) * 0.5f;
        float stands = pad.Hi.Y - floor;
        // The sill: the highest piece under 30 cm that reaches the mouth (the front face: the look's front turned into the world).
        N.Vector3 front = s.PointOf(anchor, block, look.Front.Value.Normal() * 0.5f) * s.Grid.CellSize - s.PointOf(anchor, block, N.Vector3.Zero) * s.Grid.CellSize;
        front = N.Vector3.Normalize(front);
        // The pod stands in its back cells; the ones before them are its way out, empty.
        float mouth = N.Vector3.Dot(front, (lo + hi) * 0.5f) - 0.5f * MathF.Abs(N.Vector3.Dot(front, hi - lo)) + s.Grid.CellSize;
        float past = pieces.SelectMany(c => c.Points).Max(v => N.Vector3.Dot(front, v)) - mouth;
        float sill = low.Where(b => MathF.Max(N.Vector3.Dot(front, b.Lo), N.Vector3.Dot(front, b.Hi)) > mouth - 0.01f).Max(b => b.Hi.Y) - floor;

        Show(s);
        Aabb box = Person(new Vector3(spot.X, pad.Hi.Y, spot.Z), false, out Node3D figure);
        Transform3D placed = figure.GlobalTransform;
        var body = CharacterModel.Triangles(figure).Select(t => Convex.Flat(t.Select(v => (placed * v).ToNumerics()).ToArray())).ToList();
        N.Vector3 bodyLo = body.Select(b => b.Lo).Aggregate(N.Vector3.Min), bodyHi = body.Select(b => b.Hi).Aggregate(N.Vector3.Max);

        // Each piece's side of the body, by its middle: over the head, under the feet, or the way it lies across from the body's axis.
        string Side(Convex c)
        {
            N.Vector3 m = c.Points.Aggregate(N.Vector3.Zero, (a, v) => a + v) / c.Points.Length, d = m - spot;
            if (m.Y >= bodyHi.Y) return "over head";
            if (m.Y <= pad.Hi.Y + 0.02f) return "under feet";
            N.Vector3 across = N.Vector3.Cross(front, N.Vector3.UnitY); // as seen from the front, its left
            float f = N.Vector3.Dot(d, front), l = N.Vector3.Dot(d, across);
            return MathF.Abs(l) >= MathF.Abs(f) ? (l > 0 ? "left" : "right") : f > 0 ? "front" : "back";
        }
        string[] sides = { "left", "right", "back", "front", "over head", "under feet" };
        var gaps = sides.ToDictionary(k => k, _ => float.PositiveInfinity);
        foreach (Convex c in pieces)
        {
            string side = Side(c);
            if (Convex.BoxGap(c, bodyLo, bodyHi) >= gaps[side]) continue;
            foreach (Convex t in body)
                if (Convex.BoxGap(c, t.Lo, t.Hi) < gaps[side]) gaps[side] = MathF.Min(gaps[side], Convex.Gap(c, t));
        }
        // The pod's own pieces against each other, and against its box. A recess's walls and back lie inside the piece whose face its
        // window is cut in, behind the window: that is its hollow, not two pieces passing into each other; anything else of them out
        // of that piece, or out from behind the window, is.
        bool Within(N.Vector3 v, Convex c) => N.Vector3.Min(v, c.Lo - new N.Vector3(1e-4f)) == c.Lo - new N.Vector3(1e-4f) && N.Vector3.Max(v, c.Hi + new N.Vector3(1e-4f)) == c.Hi + new N.Vector3(1e-4f);
        bool Behind(N.Vector3 v, (N.Vector3[] At, N.Vector3 N) w) => N.Vector3.Dot(v - w.At[0], w.N) <= 1e-4f
            && w.At.Select((a, k) => N.Vector3.Dot(N.Vector3.Cross(w.At[(k + 1) % w.At.Length] - a, v - a), w.N)).All(x => x >= -1e-6f);
        bool HollowOf(Convex relief, Convex solid) => relief.Points.All(v => Within(v, solid))
            && windows.Any(w => w.At.All(v => Within(v, solid)) && relief.Points.All(v => Behind(v, w)));
        float deepest = 0f;
        string worst = "";
        for (int i = 0; i < pieces.Count; i++)
            for (int j = i + 1; j < pieces.Count; j++)
            {
                if (Convex.BoxGap(pieces[i], pieces[j].Lo, pieces[j].Hi) > 0f || HollowOf(pieces[i], pieces[j]) || HollowOf(pieces[j], pieces[i])) continue;
                float g = Convex.Gap(pieces[i], pieces[j]);
                if (g < deepest) (deepest, worst) = (g, $" (round {(pieces[i].Lo + pieces[i].Hi) * 0.5f:F2} and {(pieces[j].Lo + pieces[j].Hi) * 0.5f:F2})");
            }
        float outside = pieces.SelectMany(c => c.Points).Max(v => MathF.Max(MathF.Max(lo.X - v.X, v.X - hi.X), MathF.Max(MathF.Max(lo.Y - v.Y, v.Y - hi.Y), MathF.Max(lo.Z - v.Z, v.Z - hi.Z))));

        string Gap(string k) => float.IsPositiveInfinity(gaps[k]) ? "open" : $"{gaps[k]:F3}";
        string numbers = string.Join("  ", sides.Select(k => $"{k} {Gap(k)}")) + $"  sill {sill:F3}  stands {stands:F3}";
        GD.Print($"{name}: body {bodyHi.X - bodyLo.X:F2} wide, {bodyHi.Z - bodyLo.Z:F2} deep, {bodyHi.Y - bodyLo.Y:F2} tall; {pieces.Count} pieces; gaps, m: {numbers}");
        Check(sides.Take(5).All(k => gaps[k] > 0.005f), $"{name}: the standing body clears every piece round it and over it by more than 5 mm ({numbers})");
        Check(MathF.Abs(gaps["under feet"]) <= 0.002f, $"{name}: the body stands on its pad, its soles on it within 2 mm (under feet {gaps["under feet"]:F4} m)");
        Check(deepest >= -0.0005f, $"{name}: no two of its {pieces.Count} pieces pass into each other (deepest {-deepest * 1000:F1} mm{worst})");
        Check(MathF.Max(outside, past) <= 0.0005f, $"{name}: every piece inside the 1x3x1 at its back (farthest out {MathF.Max(MathF.Max(outside, past), 0f) * 1000:F1} mm)");

        // The sheet: the front on the left, on the right the side cut away just outside the body's left flank (as seen from the front).
        var halves = new List<Image>();
        Vector3 middle = ((lo + hi) * 0.5f).ToGodot(), ahead = front.ToGodot(), left = ahead.Cross(Vector3.Up);
        float cut = Enumerable.Range(0, 8).Max(i => box.GetEndpoint(i).Dot(left)) + 0.01f;
        foreach (bool side in new[] { false, true })
        {
            _view.Size = new Vector2I(W / 2, H);
            _cam.Projection = Camera3D.ProjectionType.Orthogonal;
            _cam.Size = 3.9f;
            _lamp.Visible = false;
            Vector3 from = side ? left : ahead;
            Vector3 at = side ? middle + left * (cut - middle.Dot(left)) : middle;
            _cam.Near = side ? 40f : 0.05f; // the side: everything nearer than the cut is cut away
            _cam.LookAtFromPosition(at + from * 40f, at, Vector3.Up);
            for (int f = 0; f < 2; f++) yield return 0;
            var labels = new List<(string, Vector3, bool)>();
            Vector3 corner = at + _cam.GlobalTransform.Basis.X * -1.68f + Vector3.Up * 1.85f;
            if (!side)
            {
                labels.Add(($"{name}  front", corner, true));
                foreach (var (k, n) in sides.Select((k, n) => (k, n)))
                    labels.Add(($"{k} {Gap(k)} m", corner + Vector3.Down * (0.16f * (n + 1)), true));
                labels.Add(($"sill {sill:F3} m", corner + Vector3.Down * (0.16f * 7), true));
                labels.Add(($"stands {stands:F3} m", corner + Vector3.Down * (0.16f * 8), true));
            }
            else labels.Add(($"{name}  side, cut at the body's flank", corner, true));
            Captions(labels);
            for (int f = 0; f < 5; f++) yield return 0;
            Image half = _view.GetTexture().GetImage();
            half.Convert(Image.Format.Rgba8);
            halves.Add(half);
        }
        _cam.Near = 0.05f;
        var sheet = Image.CreateEmpty(W, H, false, Image.Format.Rgba8);
        for (int i = 0; i < 2; i++) sheet.BlitRect(halves[i], new Rect2I(0, 0, W / 2, H), new Vector2I(i * W / 2, 0));
        sheet.FillRect(new Rect2I(W / 2 - 1, 0, 2, H), new Color(0.35f, 0.35f, 0.38f));
        Save(sheet, $"greyed-cryopod-{state}-fit.png");
    }

    /// <summary>
    /// A convex piece in metres, for the gap between two by separating axes: its corners, its faces' normals (a flat piece's, and its
    /// edges' in its plane) and its edges' directions, and its bounds.
    /// </summary>
    sealed class Convex
    {
        public N.Vector3[] Points;
        public List<N.Vector3> Normals = new(), Edges = new();
        public N.Vector3 Lo, Hi;

        Convex(N.Vector3[] points)
        {
            Points = points;
            Lo = points.Aggregate(N.Vector3.Min);
            Hi = points.Aggregate(N.Vector3.Max);
        }

        static void AddDir(List<N.Vector3> list, N.Vector3 d)
        {
            if (d.LengthSquared() < 1e-12f) return;
            d = N.Vector3.Normalize(d);
            if (!list.Any(x => MathF.Abs(N.Vector3.Dot(x, d)) > 0.9999f)) list.Add(d);
        }

        static N.Vector3 Newell(N.Vector3[] f)
        {
            N.Vector3 n = N.Vector3.Zero;
            for (int i = 0; i < f.Length; i++) n += N.Vector3.Cross(f[i], f[(i + 1) % f.Length]);
            return n;
        }

        /// <summary>One flat convex polygon (a triangle of the body, a decal, a pane).</summary>
        public static Convex Flat(N.Vector3[] polygon)
        {
            var c = new Convex(polygon);
            N.Vector3 n = Newell(polygon);
            AddDir(c.Normals, n);
            for (int i = 0; i < polygon.Length; i++)
            {
                N.Vector3 e = polygon[(i + 1) % polygon.Length] - polygon[i];
                AddDir(c.Edges, e);
                AddDir(c.Normals, N.Vector3.Cross(n, e));
            }
            return c;
        }

        /// <summary>
        /// A piece's faces as convex pieces: whole if they close round a convex solid (every edge met twice, every corner behind every
        /// face), else each face on its own (an open band of glass, a round open at its end).
        /// </summary>
        public static IEnumerable<Convex> Of(List<N.Vector3[]> faces)
        {
            var points = faces.SelectMany(f => f).ToArray();
            N.Vector3 mid = points.Aggregate(N.Vector3.Zero, (a, v) => a + v) / points.Length;
            (long, long, long) Key(N.Vector3 v) => ((long)MathF.Round(v.X * 1e4f), (long)MathF.Round(v.Y * 1e4f), (long)MathF.Round(v.Z * 1e4f));
            var edges = new Dictionary<((long, long, long), (long, long, long)), int>();
            foreach (N.Vector3[] f in faces)
                for (int i = 0; i < f.Length; i++)
                {
                    var (a, b) = (Key(f[i]), Key(f[(i + 1) % f.Length]));
                    if (a == b) continue;
                    var k = a.CompareTo(b) < 0 ? (a, b) : (b, a);
                    edges[k] = edges.GetValueOrDefault(k) + 1;
                }
            bool closed = faces.Count >= 4 && edges.Values.All(n => n == 2);
            bool convex = closed && faces.All(f =>
            {
                N.Vector3 n = Newell(f);
                if (n.LengthSquared() < 1e-12f) return true;
                n = N.Vector3.Normalize(n);
                N.Vector3 o = f.Aggregate(N.Vector3.Zero, (a, v) => a + v) / f.Length;
                if (N.Vector3.Dot(n, o - mid) < 0) n = -n;
                return points.All(v => N.Vector3.Dot(n, v - o) <= 1e-4f);
            });
            if (!convex)
            {
                foreach (N.Vector3[] f in faces) yield return Flat(f);
                yield break;
            }
            var c = new Convex(points);
            foreach (N.Vector3[] f in faces)
            {
                AddDir(c.Normals, Newell(f));
                for (int i = 0; i < f.Length; i++) AddDir(c.Edges, f[(i + 1) % f.Length] - f[i]);
            }
            yield return c;
        }

        /// <summary>The gap between a piece's bounds and a box, m (below 0: they overlap): never more than the true gap.</summary>
        public static float BoxGap(Convex a, N.Vector3 lo, N.Vector3 hi)
        {
            N.Vector3 d = N.Vector3.Max(lo - a.Hi, a.Lo - hi);
            return MathF.Max(d.X, MathF.Max(d.Y, d.Z));
        }

        /// <summary>
        /// The gap between two convex pieces, m: the widest of the separating axes tried (each piece's face normals, the three axes and
        /// the crossings of their edges); below 0, they pass into each other at least that deep on every axis tried.
        /// </summary>
        public static float Gap(Convex a, Convex b)
        {
            float best = float.MinValue;
            void Try(N.Vector3 axis)
            {
                if (axis.LengthSquared() < 1e-12f) return;
                axis = N.Vector3.Normalize(axis);
                float loA = float.MaxValue, hiA = float.MinValue, loB = float.MaxValue, hiB = float.MinValue;
                foreach (N.Vector3 v in a.Points) { float t = N.Vector3.Dot(axis, v); loA = MathF.Min(loA, t); hiA = MathF.Max(hiA, t); }
                foreach (N.Vector3 v in b.Points) { float t = N.Vector3.Dot(axis, v); loB = MathF.Min(loB, t); hiB = MathF.Max(hiB, t); }
                best = MathF.Max(best, MathF.Max(loB - hiA, loA - hiB));
            }
            Try(N.Vector3.UnitX); Try(N.Vector3.UnitY); Try(N.Vector3.UnitZ);
            foreach (N.Vector3 n in a.Normals) Try(n);
            foreach (N.Vector3 n in b.Normals) Try(n);
            foreach (N.Vector3 x in a.Edges)
                foreach (N.Vector3 y in b.Edges) Try(N.Vector3.Cross(x, y));
            return best;
        }
    }
}
