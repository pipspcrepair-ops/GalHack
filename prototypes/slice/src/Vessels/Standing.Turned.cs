using System;
using System.Collections.Generic;
using GalHack.Physics.Engine;
using Godot;

namespace Slice.Vessels;

/// <summary>
/// A craft turned to ground its legs can't take up level (T4.5; the owner, 27 Dec: "allow the ship to tilt so it can rest on the slope."): as far as it takes for every foot to stand with its hull
/// clear of the ground, and no further. For a craft PLACE sets down only: a ship that lands stands level (<see cref="On"/>).
/// </summary>
public sealed partial class Standing
{
    /// <summary>How it stands over a spot: turned how, its origin's height, the most left under a foot, m, and how far it is turned off level, radians.</summary>
    public readonly record struct Stance(Basis Turned, float Y, float Gap, float Lean)
    {
        /// <summary>Less left under a foot, or as little with less of a turn.</summary>
        public bool Betters(in Stance? other) => other is not { } o || Gap < o.Gap - Near || Gap < o.Gap + Near && Lean < o.Lean - Still;
    }

    /// <summary>
    /// A foot's reach is asked to go this deep past its ground, m; two gaps this near are one; one that turns less than <see cref="Still"/> more between two looks has come to rest, two turns within
    /// <see cref="Finer"/> are one at the limit, and a lesser turn is less by <see cref="Less"/>, radians.
    /// </summary>
    const float Into = 0.01f, Near = 0.02f, Still = 2e-4f, Finer = 0.008f, Less = 0.015f;

    /// <summary>
    /// Looks at the ground it takes at most (a turn moves every foot a little over its ground); the turns looked over, so far apart and to so many sides, and how many of the likeliest of them are begun
    /// from; and halvings of what is left under a foot where no turn has every foot down.
    /// </summary>
    const int Looks = 14, Rings = 5, Round = 12, Likeliest = 4, Halvings = 5;

    /// <summary>
    /// How it stands over a spot turned the least that has every foot on its ground and its hull clear of it, its heading kept; where no turn does, the one that leaves the least under a foot, no more
    /// than <see cref="Most"/>. Null where none within <paramref name="most"/> (radians) leaves as little as that, or none betters <paramref name="than"/>.
    /// </summary>
    public Stance? Turned(in Underfoot on, Basis level, float x, float z, float most, Stance? than = null)
    {
        Stance? stands = null;
        foreach (bool _ in Turning(on, level, x, z, most, than, s => stands = s)) { }
        return stands;
    }

    /// <summary>The same a few looks at a time, for one that has a frame to share: it is told once all of them are had.</summary>
    public IEnumerable<bool> Turning(Underfoot on, Basis level, float x, float z, float most, Stance? than, Action<Stance?> found)
    {
        if (_legs.Length == 0) yield break;
        var so = new Looked(_legs.Length) { Best = than };
        var turns = new List<(float Gap, Vector2 Up)>();
        // (One with every foot down is known: only a lesser turn that has them down too betters it.)
        if (than is { Gap: < Near })
        {
            foreach (bool _ in Seek(on, level, x, z, MathF.Min(most, than.Value.Lean), 0f, so)) yield return false;
            yield return false;
        }
        else
        {
            // (No turn that leaves as much as is known already, none that leaves less.)
            foreach (bool _ in Seek(on, level, x, z, most, MathF.Min(Most, than?.Gap ?? Most), so)) yield return false;
            yield return false;
            if (so.Found)
                foreach (bool _ in Seek(on, level, x, z, most, 0f, so)) yield return false;
            if (!so.Found)
            {
                // None from level has every foot down: all its turns are looked over by their feet alone, and those that may leave less than any yet, the least first, with the hull too (which only holds it higher).
                yield return false;
                for (int ring = 1; ring <= Rings; ring++)
                {
                    Around(turns, on, level, x, z, most, ring);
                    yield return false;
                }
                turns.Sort((a, b) => a.Gap.CompareTo(b.Gap)); // (the likeliest first)
                foreach (var (feet, up) in turns)
                {
                    if (feet > (so.Best?.Gap ?? Most + Near) - Near) break;
                    foreach (bool _ in Stood(on, Leaning(up) * level, up, x, z, so)) yield return false;
                    if (so.Stood is var stance && stance.Gap <= Most + 1e-4f && stance.Betters(so.Best)) so.Best = stance;
                    yield return false;
                }
                // (Not one: there may be some between them.)
                for (int i = 0; i < Math.Min(Likeliest, turns.Count) && so.Best == null; i++)
                {
                    foreach (bool _ in Seek(on, level, x, z, most, Most, so, turns[i].Up)) yield return false;
                    yield return false;
                }
                // And from the best of them on to where it leaves the least.
                float no = 0f;
                for (int i = 0; i < Halvings && so.Best is { Gap: >= Near } least && so.Best != than; i++)
                {
                    float mid = (no + least.Gap) * 0.5f;
                    Vector3 up = (least.Turned * level.Inverse()).Inverse() * Vector3.Up;
                    foreach (bool _ in Seek(on, level, x, z, most, mid, so, new Vector2(up.X, up.Z))) yield return false;
                    if (!so.Found) no = mid;
                    yield return false;
                }
            }
        }
        // On broken ground a lesser turn may do as well, past one that doesn't: asked once more for any that is less by a degree or so, from level and from the likeliest to all sides.
        if (so.Best is { Gap: < Near, Lean: > Less } first && so.Best != than)
        {
            yield return false;
            foreach (bool _ in Seek(on, level, x, z, first.Lean - Less, 0f, so)) yield return false;
            float to = so.Best.Value.Lean;
            turns.Clear();
            for (int ring = 1; ring <= Rings; ring++)
            {
                yield return false;
                Around(turns, on, level, x, z, to, ring);
            }
            turns.Sort((a, b) => a.Gap.CompareTo(b.Gap)); // (the likeliest first)
            for (int i = 0; i < Math.Min(Likeliest, turns.Count) && so.Best.Value.Lean > Less; i++)
            {
                yield return false;
                if (turns[i].Up.Length() >= MathF.Sin(so.Best.Value.Lean - Less)) continue;
                foreach (bool _ in Seek(on, level, x, z, so.Best.Value.Lean - Less, 0f, so, turns[i].Up)) yield return false;
            }
        }
        found(so.Best != than ? so.Best : null);
    }

    /// <summary>How many of its hull's points are asked after between two moments at which a search may stop for the tick: a big ship's underside is thousands of them.</summary>
    const int Few = 256;

    /// <summary>What a search for a turn has by now, as it goes on over several ticks.</summary>
    sealed class Looked
    {
        /// <summary>The best way to stand yet, and the last one looked at.</summary>
        public Stance? Best;
        public Stance Stood;
        /// <summary>Did the last <see cref="Seek"/> find what it was asked for?</summary>
        public bool Found;
        /// <summary>The hull's points that have met the ground on the way.</summary>
        public readonly List<Vector3> Met = new();
        /// <summary>By leg: how high the craft stands with that foot down, the ground under it, and under its hip.</summary>
        public readonly float[] Full, Under, Pad;
        public readonly Vector3[] Foot, Hip;

        public Looked(int legs) => (Full, Under, Pad, Foot, Hip) = (new float[legs], new float[legs], new float[legs], new Vector3[legs], new Vector3[legs]);
    }

    /// <summary>Turns to all sides, one of <see cref="Rings"/> of them up to the most it may, that leave no more than <see cref="Most"/> under a foot by its feet alone: into <paramref name="turns"/>.</summary>
    void Around(List<(float Gap, Vector2 Up)> turns, in Underfoot on, Basis level, float x, float z, float most, int ring)
    {
        Span<float> full = stackalloc float[_legs.Length];
        for (int way = 0; way < Round; way++)
        {
            (float s, float c) = MathF.SinCos((way + (ring & 1) * 0.5f) * MathF.Tau / Round);
            Vector2 up = new Vector2(c, s) * MathF.Sin(most * ring / Rings);
            if (Feet(on.Foot, Leaning(up) * level, x, z, full, out _) is { } y && Gap(full, y, float.PositiveInfinity) is var left && left <= Most) turns.Add((left, up));
        }
    }

    /// <summary>How it stands so turned, into <see cref="Looked.Stood"/>: as high as its feet reach, or its hull lies.</summary>
    IEnumerable<bool> Stood(Underfoot on, Basis turned, Vector2 up, float x, float z, Looked so)
    {
        if (Feet(on.Foot, turned, x, z, so.Full, out _) is not { } y)
        {
            so.Stood = new(turned, 0f, float.PositiveInfinity, 0f);
            yield break;
        }
        foreach (bool _ in Lifted(on, turned, up, x, z, y, so)) yield return false;
    }

    /// <summary>Lifted from where its feet have it by each point of its hull that isn't clear of the ground there, the last of them the one it lies on: into <see cref="Looked.Stood"/>.</summary>
    IEnumerable<bool> Lifted(Underfoot on, Basis turned, Vector2 up, float x, float z, float y, Looked so)
    {
        int asked = 0;
        foreach (Vector3 local in _under)
        {
            if (++asked % Few == 0) yield return false;
            Vector3 p = turned * local;
            if (on.Solid != null && !on.Solid(new Vector3(x + p.X, y + p.Y - Clear, z + p.Z), 0f) || Over(on.Top, p, x, z) is var over && over <= y + 1e-4f) continue;
            y = over;
            if (!so.Met.Contains(local)) so.Met.Add(local);
        }
        so.Stood = new(turned, y, Gap(so.Full, y, float.PositiveInfinity), MathF.Asin(MathF.Min(up.Length(), 1f)));
    }

    /// <summary>
    /// The least turn that leaves no more than <paramref name="gap"/> under any foot, into <see cref="Looked.Best"/> where it betters it; <see cref="Looked.Found"/> tells whether there is one. Looked for from how it stands turned so far
    /// already (<paramref name="up"/>), or from level.
    ///
    /// <para>The world's up as the level craft sees it, (x, z) of it, is what is looked for: a point of the craft lies that much higher or lower for it, so "this point of it is so far over its ground while
    /// that one is over its own" is a half plane of those two numbers, and the least turn is the point of them all nearest none. The ground under a point changes as the craft turns, so it is asked
    /// again there till the turn grows no less, a little deeper each time it didn't stand: on ground of many small faces it steps to and fro otherwise.</para>
    /// </summary>
    IEnumerable<bool> Seek(Underfoot on, Basis level, float x, float z, float most, float gap, Looked so, Vector2 up = default)
    {
        so.Found = false;
        (float[] full, float[] under, float[] pad, Vector3[] foot, Vector3[] hip) = (so.Full, so.Under, so.Pad, so.Foot, so.Hip);
        for (int i = 0; i < _legs.Length; i++) (hip[i], foot[i]) = (level * _legs[i].Hip.ToGodot(), level * (_legs[i].Hip.ToGodot() + Vector3.Down * _legs[i].Length));
        var hull = new List<(Vector3 At, float Ground)>();
        var halves = new List<Vector3>();
        Vector2 fell = Vector2.Zero;
        Vector2? stood = null;
        float into = Into, limit = MathF.Sin(most);
        for (int look = 0; look < Looks; look++)
        {
            Basis turn = Leaning(up), turned = turn * level;
            if (Feet(on.Foot, turned, x, z, full, out _) is not { } y)
            {
                so.Found = false;
                yield break;
            }
            foreach (Vector3 local in so.Met) y = MathF.Max(y, Over(on.Top, turned * local, x, z));
            float left = Gap(full, y, float.PositiveInfinity);
            bool stands = left <= gap + 1e-4f;
            if (stands || left <= Most && !(left > so.Best?.Gap - Near))
            {
                // Its feet do, or do better than any yet: is the rest of its hull clear?
                foreach (bool _ in Lifted(on, turned, up, x, z, y, so)) yield return false;
                Stance stance = so.Stood;
                (y, stands) = (stance.Y, stance.Gap <= gap + 1e-4f);
                if (stance.Gap <= Most + 1e-4f && stance.Betters(so.Best)) so.Best = stance;
            }
            // It stands as high as the first of its feet reaches whose leg needn't fold past its pad (<see cref="Reached"/>), or as its hull lies: no foot reaches more than the gap short of either.
            float cos = MathF.Sqrt(MathF.Max(0f, 1f - up.LengthSquared()));
            for (int i = 0; i < _legs.Length; i++)
            {
                Vector3 at = turn * foot[i], face = turn * hip[i];
                (under[i], pad[i]) = (on.Foot(x + at.X, z + at.Z), on.Foot(x + face.X, z + face.Z));
            }
            hull.Clear();
            foreach (Vector3 local in so.Met)
            {
                Vector3 point = level * local, at = turn * point;
                hull.Add((point, on.Top(x + at.X, z + at.Z) + Clear));
            }
            Vector2? next = null;
            for (int first = 0; first < (gap > 0f ? _legs.Length : 1); first++)
            {
                halves.Clear();
                for (int i = 0; i < _legs.Length; i++)
                {
                    if (gap > 0f && i != first) Half(foot[i], under[i] + gap - into, foot[first], under[first]);
                    if (gap <= 0f || i == first)
                        for (int j = 0; j < _legs.Length; j++) Half(foot[i], under[i] - into, hip[j], pad[j]);
                    foreach (var (point, ground) in hull) Half(foot[i], under[i] + gap - into, point, ground);
                }
                if (Nearest(halves) is { } to && to.Length() < (next?.Length() ?? float.PositiveInfinity)) next = to;
            }
            so.Found |= stands;
            if (!stands) fell = up;
            // Past the most it may turn, how it stands turned as far as that is asked: where it does, it is halfway back from there to where it last didn't, and so on.
            if (stands && up.Length() >= limit) stood = up;
            if (stood is { } far)
            {
                if (far.DistanceTo(fell) < Finer) yield break;
                up = (far + fell) * 0.5f;
                continue;
            }
            if (next is not { } there || stands && there.Length() > up.Length() - Still) yield break;
            if (!stands) into += Into;
            if (there.Length() >= limit) there *= limit / there.Length() * 1.00001f;
            // (Where it doesn't, the ground it would lie on there may ask for another turn, or a lesser one; the same again, and none within the limit stands.)
            if (up.Length() >= limit && there.DistanceTo(up) < Finer) yield break;
            up = there;

            // One point of it comes down to a height no later than another to its own: turned, each lies as much lower as it is far along the turn.
            void Half(Vector3 a, float to, Vector3 b, float its) => halves.Add(new(a.X - b.X, a.Z - b.Z, to - its - (a.Y - b.Y) * cos));
        }
    }

    /// <summary>The turn, no twist in it, after which what was (x, z) of a level craft's up is the world's.</summary>
    static Basis Leaning(Vector2 up) => up == Vector2.Zero ? Basis.Identity : new(new Quaternion(new Vector3(up.X, MathF.Sqrt(MathF.Max(0f, 1f - up.LengthSquared())), up.Y), Vector3.Up));

    /// <summary>The point nearest none that lies in every half plane (x·X + y·Y no more than Z), or null with none: each that the nearest so far lies out of has it on its own edge.</summary>
    static Vector2? Nearest(List<Vector3> halves)
    {
        Vector2 at = Vector2.Zero;
        for (int i = 0; i < halves.Count; i++)
        {
            var edge = new Vector2(halves[i].X, halves[i].Y);
            if (edge.Dot(at) <= halves[i].Z + 1e-5f) continue;
            float wide = edge.LengthSquared();
            if (wide < 1e-6f) return null; // (a leg over its own pad: no turn helps it)
            Vector2 from = edge * (halves[i].Z / wide), along = new Vector2(-edge.Y, edge.X) / MathF.Sqrt(wide);
            float lo = float.NegativeInfinity, hi = float.PositiveInfinity;
            for (int j = 0; j < i; j++)
            {
                var other = new Vector2(halves[j].X, halves[j].Y);
                float slope = other.Dot(along), room = halves[j].Z - other.Dot(from);
                if (MathF.Abs(slope) < 1e-5f)
                {
                    if (room < -1e-4f) return null;
                }
                else if (slope > 0f) hi = MathF.Min(hi, room / slope);
                else lo = MathF.Max(lo, room / slope);
            }
            if (lo > hi + 1e-5f) return null;
            at = from + along * MathF.Max(lo, MathF.Min(hi, 0f));
        }
        return at;
    }
}
