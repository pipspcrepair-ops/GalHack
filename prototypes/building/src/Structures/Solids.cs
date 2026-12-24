using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>A box a block collides by, in its own unturned frame, in cells from its anchor's middle (<see cref="Footprint.PartPoint"/>'s frame).</summary>
public readonly record struct SolidBox(Vector3 Min, Vector3 Max)
{
    public float Volume => (Max.X - Min.X) * (Max.Y - Min.Y) * (Max.Z - Min.Z);

    public SolidBox With(in SolidBox o) => new(Vector3.Min(Min, o.Min), Vector3.Max(Max, o.Max));

    public bool Holds(Vector3 p, float inside) =>
        p.X > Min.X + inside && p.Y > Min.Y + inside && p.Z > Min.Z + inside && p.X < Max.X - inside && p.Y < Max.Y - inside && p.Z < Max.Z - inside;

    /// <summary>How far a point lies out of it, squared: 0 inside.</summary>
    public float Off(Vector3 p) => Vector3.DistanceSquared(p, Vector3.Clamp(p, Min, Max));

    /// <summary>Does another lie in it, but for this much?</summary>
    public bool Covers(in SolidBox o, float slack) =>
        o.Min.X >= Min.X - slack && o.Min.Y >= Min.Y - slack && o.Min.Z >= Min.Z - slack && o.Max.X <= Max.X + slack && o.Max.Y <= Max.Y + slack && o.Max.Z <= Max.Z + slack;
}

/// <summary>
/// What a block that doesn't fill its cells collides by: one plain box round what is drawn of it, however finely that is drawn (owner, 24 Dec).
/// It is more than one only where one would stand in open air a sleeper moves through or shoots past: a frame walked into or through, a
/// chair's seat and its back, a mast on its foot. The one place this is worked out: what a body, a sleeper, a shot and a placing hand meet
/// all read it, so they agree. What seals, covers, stops light and gives a middle of mass stays the drawn parts' own.
///
/// Its drawn parts are put together, the pair that adds the least first, as long as the box round two of them has no point further than a gap
/// (<see cref="Gap"/>, <see cref="Entered"/>) from something drawn, but for the space under a thing too low to crouch under.
/// A door keeps its own (its leaf shut, its frame open).
/// </summary>
public static class Solids
{
    /// <summary>How far a block may be met from what is drawn of it, m.</summary>
    public const float Gap = 0.6f;

    /// <summary>The same for one that a sleeper steps into or through, m: half a body's width, so that no way in is closed.</summary>
    public const float Entered = 0.35f;

    /// <summary>A point on a part's own edge is under it, m.</summary>
    const float Edge = 0.001f;

    /// <summary>What nobody gets under, m: a little under a crouching sleeper.</summary>
    const float Low = 1.0f;

    static readonly HashSet<string> StepsInto = new() { "grav-lift", "teleporter", "healing-booth", "cryopod", "shower" };

    /// <summary>How far this block may be met from what is drawn of it, m.</summary>
    public static float GapOf(BlockType t) => StepsInto.Contains(t.Function) ? Entered : Gap;

    /// <summary>The boxes this block collides by as it stands (its lid shut, switched on, in its other mode).</summary>
    public static SolidBox[] Of(BlockType t, in Block b)
    {
        int key = (b.Open ? 1 : 0) | (b.Off ? 2 : 0) | (b.Alt ? 4 : 0);
        return t.Solid[key] ??= t.IsDoor ? Drawn(t, b).ToArray() : Work(Drawn(t, b), GapOf(t)); // (worked out twice at worst, the same both times: a worker may ask as another does)
    }

    /// <summary>Its parts there as it stands, each as the box round it.</summary>
    public static List<SolidBox> Drawn(BlockType t, in Block b)
    {
        var list = new List<SolidBox>();
        foreach (Part p in t.Parts)
            if (p.Shows(b)) list.Add(new SolidBox(Footprint.PartPoint(t, p.Min), Footprint.PartPoint(t, p.Max)));
        return list;
    }

    static SolidBox[] Work(List<SolidBox> drawn, float gap)
    {
        var boxes = Outer(drawn);
        Join(boxes, drawn, gap);
        return boxes.ToArray();
    }

    /// <summary>Without those that lie in a bigger one.</summary>
    static List<SolidBox> Outer(List<SolidBox> boxes)
    {
        var kept = new List<SolidBox>();
        foreach (SolidBox b in boxes.OrderByDescending(b => b.Volume))
            if (!kept.Any(k => k.Covers(b, 0f))) kept.Add(b);
        return kept;
    }

    /// <summary>Puts pairs together, the one that adds the least first, while each box round two stands within this of what is drawn.</summary>
    static void Join(List<SolidBox> boxes, List<SolidBox> drawn, float gap)
    {
        var refused = new HashSet<(SolidBox, SolidBox)>();
        while (true)
        {
            var pairs = new List<(float Adds, int A, int B)>();
            for (int i = 0; i < boxes.Count; i++)
                for (int j = i + 1; j < boxes.Count; j++)
                    if (!refused.Contains((boxes[i], boxes[j]))) pairs.Add((boxes[i].With(boxes[j]).Volume - boxes[i].Volume - boxes[j].Volume, i, j));
            bool joined = false;
            foreach (var (_, i, j) in pairs.OrderBy(p => p.Adds))
            {
                SolidBox round = boxes[i].With(boxes[j]);
                if (!Close(round, drawn, gap)) { refused.Add((boxes[i], boxes[j])); continue; }
                boxes.RemoveAt(j);
                boxes.RemoveAt(i);
                boxes.RemoveAll(b => round.Covers(b, 0f));
                boxes.Add(round);
                joined = true;
                break;
            }
            if (!joined) return;
        }
    }

    /// <summary>
    /// Does every point of this box's skin lie this near something drawn, or low under it? Its corners first, then its faces. Of one a sleeper
    /// stands in, all within it too: a pod shut round its sleeper is drawn all round, and hollow.
    /// </summary>
    static bool Close(in SolidBox box, List<SolidBox> drawn, float gap)
    {
        foreach (Vector3 p in Skin(box, float.MaxValue)) if (!Near(p, drawn, gap)) return false;
        foreach (Vector3 p in Skin(box, 0.1f)) if (!Near(p, drawn, gap)) return false;
        if (gap != Entered) return true;
        for (float x = box.Min.X; x < box.Max.X; x += 0.1f)
            for (float y = box.Min.Y; y < box.Max.Y; y += 0.1f)
                for (float z = box.Min.Z; z < box.Max.Z; z += 0.1f)
                    if (!Near(new Vector3(x, y, z), drawn, gap)) return false;
        return true;
    }

    /// <summary>Is a point this near one of these, or under one where nobody gets?</summary>
    public static bool Near(Vector3 p, List<SolidBox> drawn, float gap)
    {
        foreach (SolidBox b in drawn)
            if (b.Off(p) <= gap * gap || gap == Gap && p.X >= b.Min.X - Edge && p.X <= b.Max.X + Edge && p.Z >= b.Min.Z - Edge && p.Z <= b.Max.Z + Edge && b.Min.Y > p.Y && b.Min.Y - p.Y < Low) return true;
        return false;
    }

    /// <summary>Points on a box's six faces, their edges among them, no further apart than this.</summary>
    public static IEnumerable<Vector3> Skin(SolidBox box, float apart)
    {
        Vector3 size = box.Max - box.Min;
        for (int axis = 0; axis < 3; axis++)
        {
            int u = (axis + 1) % 3, v = (axis + 2) % 3;
            int nu = Math.Max(1, (int)MathF.Ceiling(size[u] / apart)), nv = Math.Max(1, (int)MathF.Ceiling(size[v] / apart));
            for (int i = 0; i <= nu; i++)
                for (int j = 0; j <= nv; j++)
                {
                    Vector3 p = box.Min;
                    p[u] += size[u] * i / nu;
                    p[v] += size[v] * j / nv;
                    yield return p;
                    p[axis] = box.Max[axis];
                    yield return p;
                }
        }
    }
}
