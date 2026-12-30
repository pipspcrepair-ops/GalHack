using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Terrain;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Surface;
using Structure = GalHack.Structures.Structure;

namespace Slice.Vessels;

/// <summary>
/// How a structure stands on its footing (<see cref="Underfoot"/>: the ground, or a bridge's deck), landed: the one rule for a craft set down whole (PLACE), a blueprint's ghost, the craft built
/// from it and the spot a ship in the sky picks to land on. As low as lets every foot reach the ground under it, each telescoping leg out as far as its own ground is (the gear's rule,
/// <see cref="LandingGear.Short"/>: a flown landing settles the same way), down till its hull is on the ground where that comes first. A foot
/// over ground lower than that hangs. Without legs, or with none that reaches past its hull, it rests on its hull. A spot fits a craft where nothing is left under any foot (<see cref="On"/>),
/// and where none fits it may be set down on one that leaves less than <see cref="Past"/>.
/// </summary>
public sealed partial class Standing
{
    /// <summary>The hull is kept this far off the ground, m: its sweep's own margin; and a foot this far off it reaches it.</summary>
    const float Clear = 0.02f, Short = 0.05f;

    /// <summary>Less than this left is nothing left, m. A length a processor counts: a graphics driver may have ours take the tiniest numbers for nothing, and then nothing is less than they are.</summary>
    public const float Any = 0.0001f;

    /// <summary>The underside of the hull at each corner and middle of its columns, lowest first, and its lowest layer's count of them.</summary>
    readonly Vector3[] _under;
    readonly int _lowest;
    readonly GearLeg[] _legs;

    /// <summary>The legs it stands on: those that reach level ground with its hull clear of it. None: it stands on its hull.</summary>
    public IReadOnlyList<GearLeg> Legs => _legs;

    /// <summary>The underside of its hull at each corner and middle of its columns, in its own frame, m.</summary>
    public IReadOnlyList<Vector3> Underside => _under;

    /// <summary>How far from its origin any of what it stands on lies on the map, m.</summary>
    public readonly float Reach;

    /// <summary>Half a foot's width, m.</summary>
    public readonly float Pad;

    /// <summary>The most it may leave under a foot, m, by its size (data/slice.json build.craftGap); without legs, how far the ground may lie under its lowest layer, and such a spot fits it.</summary>
    public readonly float Most;

    /// <summary>The most PLACE turns it off level to a slope, radians (<see cref="Turned"/>).</summary>
    public readonly float MostTurn;

    /// <summary>What it leaves on a spot (<see cref="On"/>) has to be less than this for it to be set down there: just over <see cref="Most"/>, or without legs anything at all, as that has the most taken off.</summary>
    public float Past => _legs.Length > 0 ? MathF.BitIncrement(Most) : Any;

    readonly Structure _of;
    /// <summary>The top of each of its columns, at the middle and corners of it: worked out where a roof is first asked of.</summary>
    Vector3[] _tops;

    /// <param name="legs">Its landing legs (<see cref="StructureVessel.Legs"/>), none for one that rests on its hull.</param>
    public Standing(Structure s, GearLeg[] legs, Game.SliceRules.CraftGapRules rules)
    {
        _of = s;
        _legs = legs ?? Array.Empty<GearLeg>();
        _under = Array.Empty<Vector3>();
        Pad = s.Grid.CellSize * 0.5f;
        MostTurn = Mathf.DegToRad(rules.Turn);
        if (s.Count == 0) return;
        // On a grid of twice the columns, so a corner two of them share is one point: at the lower of their undersides.
        var (min, max) = s.Bounds();
        int wide = max.X - min.X + 1, deep = max.Z - min.Z + 1, across = 2 * wide + 1;
        int[] floor = s.Undersides(), low = new int[across * (2 * deep + 1)];
        Array.Fill(low, int.MaxValue);
        for (int i = 0; i < floor.Length; i++)
            if (floor[i] is not int.MaxValue and int y)
                for (int k = 0; k < 5; k++)
                {
                    int x = 2 * (i % wide), z = 2 * (i / wide), at = k == 4 ? x + 1 + (z + 1) * across : x + (k & 1) * 2 + (z + (k & 2)) * across;
                    low[at] = Math.Min(low[at], y);
                }
        int[] points = Enumerable.Range(0, low.Length).Where(i => low[i] != int.MaxValue).ToArray(), heights = Array.ConvertAll(points, i => low[i]);
        Array.Sort(heights, points);
        while (_lowest < heights.Length && heights[_lowest] == heights[0]) _lowest++;
        float cell = s.Grid.CellSize;
        Most = rules.Of(0.5f * new Vector2(wide, deep).Length() * cell);
        _under = Array.ConvertAll(points, i => new Vector3(min.X + (i % across - 1) * 0.5f, low[i] - 0.5f, min.Z + (i / across - 1) * 0.5f) * cell);
        Reach = _under.Concat(_legs.Select(l => l.Hip.ToGodot())).Max(p => new Vector2(p.X, p.Z).Length()) + cell;
        // A leg too short to reach level ground past what hangs lowest never stands on any but a bump: it is no foot to ask ground for.
        Func<float, float, float> level = (_, _) => 0f;
        if (_legs.Length > 0 && At(level, level, null, Basis.Identity, 0f, 0f, null) is var (stood, _)) _legs = Array.FindAll(_legs, l => stood + l.Hip.Y - l.Length < Short);
    }

    /// <summary>
    /// The height its origin stands at over a spot, turned as <paramref name="basis"/> has it, on whatever is there, a bridge's rail too; negative infinity with nothing under it.
    /// </summary>
    public float Height(in Underfoot on, Basis basis, float x, float z) => At(on.Top, on.Top, on.Solid, basis, x, z, null)?.Y ?? float.NegativeInfinity;

    /// <summary>
    /// How it stands over a spot, turned as <paramref name="basis"/> has it: its origin's height, and the most left there under a foot with its
    /// leg all the way out (without legs, under its lowest layer past what it may), m. Nothing left: the spot fits it. Null with nothing
    /// under it, or where at least <paramref name="under"/> is left: no better than a spot known already.
    /// </summary>
    public (float Y, float Gap)? On(in Underfoot on, Basis basis, float x, float z, float? under = null) => At(on.Foot, on.Top, on.Solid, basis, x, z, under);

    /// <summary>Whether all of it, standing with its origin at a point, is under what roofs it there: a bridge's deck.</summary>
    public bool Clears(in Underfoot on, Basis basis, Vector3 at)
    {
        if (on.Roof == null) return true;
        float cell = _of.Grid.CellSize;
        _tops ??= _of.Cells().GroupBy(c => (c.pos.X, c.pos.Z)).SelectMany(g => Enumerable.Range(0, 5).Select(k => new Vector3(g.Key.X + (k == 4 ? 0f : (k & 1) - 0.5f), g.Max(c => c.pos.Y) + 0.5f, g.Key.Z + (k == 4 ? 0f : (k >> 1) - 0.5f)) * cell)).ToArray();
        foreach (Vector3 local in _tops)
        {
            Vector3 p = at + basis * local;
            if (p.Y + Clear > on.Roof(p.X, p.Z)) return false;
        }
        return true;
    }

    /// <summary>The least that can be left under a foot there, its hull not asked, as it can only hold it higher: a few looks at the ground for <see cref="On"/>'s hundreds.</summary>
    public float LeastOn(in Underfoot on, Basis basis, float x, float z)
    {
        Span<float> full = stackalloc float[_legs.Length];
        return Feet(on.Quick, basis, x, z, full, out float lowest) is { } y ? Gap(full, y, lowest) : float.PositiveInfinity;
    }

    /// <param name="stood">What a foot stands on at a column.</param>
    /// <param name="top">What its hull meets there.</param>
    /// <param name="solid">Whether a point is in the ground, asked first where its height costs more; null to ask that of every point.</param>
    (float Y, float Gap)? At(Func<float, float, float> stood, Func<float, float, float> top, Func<Vector3, float, bool> solid, Basis basis, float x, float z, float? under)
    {
        Span<float> full = stackalloc float[_legs.Length];
        if (Feet(stood, basis, x, z, full, out float lowest) is not { } y || Gap(full, y, lowest) is var least && (least >= under || float.IsPositiveInfinity(least))) return null; // (its hull can only hold it higher)
        // The rest of the hull is asked only whether it is in the ground there: one sample each, and its top only where it is.
        foreach (Vector3 local in _under)
        {
            Vector3 p = basis * local;
            if (solid == null || solid(new Vector3(x + p.X, y + p.Y - Clear, z + p.Z), 0f))
                y = MathF.Max(y, Over(top, p, x, z)); // (its hull stops it there, short of the feet it was coming down onto)
        }
        float gap = Gap(full, y, lowest);
        return gap >= under ? null : (y, gap);
    }

    /// <summary>
    /// The height its feet have it at, its hull not asked (without legs, its lowest layer), or null with no ground: each foot's height with its leg all the way out
    /// into <paramref name="full"/>, and the lowest its lowest layer would stand at where it rests on that (infinite on its legs).
    /// </summary>
    float? Feet(Func<float, float, float> top, Basis basis, float x, float z, Span<float> full, out float lowest)
    {
        // No lower than this: its pads' faces, with their legs folded away, are out of the ground; without legs, its lowest layer. (Its legs reach along its own down: turned, a foot isn't under its hip.)
        float least = float.NegativeInfinity;
        lowest = float.PositiveInfinity;
        for (int i = 0; i < _legs.Length; i++)
        {
            Vector3 hip = basis * _legs[i].Hip.ToGodot();
            float face = top(x + hip.X, z + hip.Z) - hip.Y;
            Vector3 foot = hip + basis * Vector3.Down * _legs[i].Length;
            full[i] = foot.X == hip.X && foot.Z == hip.Z ? face + _legs[i].Length : top(x + foot.X, z + foot.Z) - foot.Y;
            least = MathF.Max(least, face);
        }
        if (_legs.Length > 0) return float.IsNegativeInfinity(least) ? null : Reached(full, least);
        for (int i = 0; i < _lowest; i++)
        {
            float over = Over(top, basis * _under[i], x, z);
            (least, lowest) = (MathF.Max(least, over), MathF.Min(lowest, over));
        }
        return float.IsNegativeInfinity(least) ? null : least;
    }

    /// <summary>The most left under a foot with its origin at a height.</summary>
    float Gap(ReadOnlySpan<float> full, float y, float lowest)
    {
        float gap = float.IsPositiveInfinity(lowest) ? 0f : y - lowest - Most;
        foreach (float foot in full) gap = MathF.Max(gap, y - foot);
        return MathF.Max(gap, 0f);
    }

    /// <summary>Where an underside point stands on its ground.</summary>
    static float Over(Func<float, float, float> top, Vector3 p, float x, float z) => top(x + p.X, z + p.Z) - p.Y + Clear;

    /// <summary>The lowest foot's reach that is still at or over <paramref name="least"/>: every foot that can stand on its ground does.</summary>
    static float Reached(ReadOnlySpan<float> full, float least)
    {
        float y = float.PositiveInfinity;
        foreach (float foot in full)
            if (foot >= least) y = MathF.Min(y, foot);
        return float.IsPositiveInfinity(y) ? least : y;
    }
}
