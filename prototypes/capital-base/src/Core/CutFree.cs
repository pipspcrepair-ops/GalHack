using System;
using System.Collections.Generic;
using System.Numerics;
using TerrainDigging.Terrain;
using TInt3 = TerrainDigging.Terrain.Int3;

namespace CapitalBase.Core;

/// <summary>
/// One block as a box in the world: its centre, the hull's orientation, half its size, and whether another block of the hull is right under it.
/// </summary>
public readonly record struct BlockBox(Vector3 Center, Quaternion Rotation, Vector3 Half, bool Stacked = false);

/// <summary>What lift-off has to cut, or why it can't.</summary>
public sealed class CutPlan
{
    /// <summary>Every terrain cell to remove, sorted, each once.</summary>
    public readonly List<TInt3> Cells = new();

    /// <summary>How many of them stand in the climb's way (the rest lie right under the hull): what the limit is on.</summary>
    public int InWay;

    /// <summary>Cells in the way that the terrain refuses to give up (bedrock: everything else digs).</summary>
    public readonly List<TInt3> Refused = new();

    /// <summary>How far the hull climbs straight up before the pilot has it, m.</summary>
    public float Climb;

    /// <summary>Why lift-off can't go ahead, or null.</summary>
    public string Refusal;

    public bool Ok => Refusal == null;

    /// <summary>How deep the deepest block sits under the terrain above it, m (0 when nothing is buried).</summary>
    public float DeepestBurial;
}

/// <summary>
/// Cutting a hull free of the ground. (Building into it is terrain-digging's ClearForStructure, through Ground.SetInto.)
///
/// <b>Lift-off.</b> A hull leaves the ground straight up. Every terrain cell that lies within
/// <c>margin</c> of a block anywhere along that climb is cut, before the hull moves:
/// the sweep of each block's box, grown by the margin, from where it is to where it
/// will be after the climb. The climb is long enough that every block's column is open sky for
/// <c>clearBand</c> metres above it. So nothing is left to snag on, and nothing under it to push it: the cells that would stand in its lowest
/// blocks go too (<see cref="Bed"/>). Ground there that can't be cut (bedrock) stops no lift-off, as the hull climbs away from it, and none of it
/// counts toward the most a lift-off may cut. A tilted hull climbs at the angle it
/// stood at (nothing levels a flying hull but its pilot), so no block swings on the way up. A plan is a pure function of the
/// blocks and the terrain, so it is the same on every machine.
/// </summary>
public static class CutFree
{
    const float Epsilon = 1e-6f;

    /// <summary>The terrain's verdict on removing one cell (terrain-digging's rules).</summary>
    public delegate Verdict CellCheck(TInt3 cell);

    public static CutPlan Plan(IReadOnlyList<BlockBox> blocks, CapitalRules.LiftoffData rules, CellCheck check)
    {
        var plan = new CutPlan();
        if (blocks.Count == 0)
        {
            plan.Climb = rules.MinClimb;
            return plan;
        }

        // How far to climb: until every block's own column is open for a band above it.
        float climb = rules.MinClimb;
        float margin = rules.Margin;
        foreach (BlockBox b in blocks)
        {
            (Vector3 lo, Vector3 hi) = Bounds(b, margin);
            float need = ClimbFor(lo, hi, rules, check, out float buried);
            plan.DeepestBurial = MathF.Max(plan.DeepestBurial, buried);
            if (need > rules.MaxClimb)
            {
                plan.Refusal = $"LIFT-OFF REFUSED · BURIED > {rules.MaxClimb:F0} m";
                plan.Climb = need;
                return plan;
            }
            climb = MathF.Max(climb, need);
        }
        plan.Climb = climb;

        // Every cell any block's grown box passes through on the way up, and whether it is in the climb's way or only under where a block stood.
        var swept = new Dictionary<TInt3, bool>();
        var up = Vector3.UnitY;
        foreach (BlockBox block in blocks)
        {
            Take(Over(block, margin), climb, true);
            if (margin > 0f && !block.Stacked) Take(Bed(block), 0f, false);
        }

        void Take(BlockBox b, float height, bool inWay)
        {
            (Vector3 lo, Vector3 hi) = Bounds(b, 0f);
            hi.Y += height;
            TInt3 a = TInt3.Floor(lo), z = TInt3.Floor(hi);
            Quaternion inverse = Quaternion.Inverse(b.Rotation);
            Vector3 axisUp = Vector3.Transform(up, inverse);
            for (int y = a.Y; y <= z.Y; y++)
            for (int zz = a.Z; zz <= z.Z; zz++)
            for (int x = a.X; x <= z.X; x++)
            {
                var cell = new TInt3(x, y, zz);
                if (swept.TryGetValue(cell, out bool known) && (known || !inWay)) continue;
                if (SweptHits(Vector3.Transform(cell.Center - b.Center, inverse), axisUp, b.Half, height)) swept[cell] = inWay;
            }
        }

        foreach (var (cell, inWay) in swept)
        {
            switch (check(cell))
            {
                case Verdict.Removable:
                    plan.Cells.Add(cell);
                    if (inWay) plan.InWay++;
                    break;
                case Verdict.AlreadyAir: break;
                default: if (inWay) plan.Refused.Add(cell); break;
            }
        }
        plan.Cells.Sort();
        plan.Refused.Sort();

        if (plan.Refused.Count > 0)
        {
            TInt3 first = plan.Refused[0];
            Verdict why = check(first);
            plan.Refusal = why == Verdict.Bedrock
                ? $"LIFT-OFF REFUSED · BEDROCK · {plan.Refused.Count} CELLS"
                : $"LIFT-OFF REFUSED · {why.ToString().ToUpperInvariant()} · {plan.Refused.Count} CELLS";
        }
        else if (plan.InWay > rules.MaxCells)
            plan.Refusal = $"LIFT-OFF REFUSED · GROUND {plan.InWay}/{rules.MaxCells} m³";
        return plan;
    }

    /// <summary>
    /// Whether any ground holds a hull: a cell in one of its blocks, or ground over one within the clear band. The same answer as its whole plan's (something to cut, something that won't be,
    /// or a block buried), told at the first such cell; a plan goes on to every last one, 60 ms and more for a wreck of 40,000 blocks. (Of ground that lies only under it, the bed a lift-off cuts, nothing is told.)
    /// </summary>
    /// <param name="open">Whether every cell from one to another is air, where the ground can tell that at once: a block with nothing else about it is passed over.</param>
    public static bool Meets(IEnumerable<BlockBox> blocks, CapitalRules.LiftoffData rules, CellCheck check, Func<TInt3, TInt3, bool> open = null)
    {
        var air = new HashSet<TInt3>(); // (cells asked already: blocks stand side by side)
        int band = Math.Max(1, (int)MathF.Ceiling(rules.ClearBand));
        foreach (BlockBox b in blocks)
        {
            (Vector3 lo, Vector3 hi) = Bounds(b, rules.Margin);
            TInt3 a = TInt3.Floor(lo), z = TInt3.Floor(hi);
            BlockBox grown = Over(b, rules.Margin);
            (lo, hi) = Bounds(grown, 0f);
            hi.Y += rules.MinClimb;
            TInt3 from = TInt3.Floor(lo), to = TInt3.Floor(hi);
            if (open != null && open(new TInt3(Math.Min(a.X, from.X), Math.Min(z.Y, from.Y), Math.Min(a.Z, from.Z)), new TInt3(Math.Max(z.X, to.X), Math.Max(z.Y + band - 1, to.Y), Math.Max(z.Z, to.Z)))) continue;
            for (int y = z.Y; y < z.Y + band; y++)
            for (int zz = a.Z; zz <= z.Z; zz++)
            for (int x = a.X; x <= z.X; x++)
                if (Solid(new TInt3(x, y, zz))) return true;
            (a, z) = (from, to);
            Quaternion inverse = Quaternion.Inverse(b.Rotation);
            Vector3 axisUp = Vector3.Transform(Vector3.UnitY, inverse);
            for (int y = a.Y; y <= z.Y; y++)
            for (int zz = a.Z; zz <= z.Z; zz++)
            for (int x = a.X; x <= z.X; x++)
            {
                var cell = new TInt3(x, y, zz);
                if (!air.Contains(cell) && SweptHits(Vector3.Transform(cell.Center - grown.Center, inverse), axisUp, grown.Half, rules.MinClimb) && Solid(cell)) return true;
            }
        }
        return false;

        bool Solid(TInt3 cell)
        {
            if (air.Contains(cell)) return false;
            if (check(cell) != Verdict.AlreadyAir) return true;
            air.Add(cell);
            return false;
        }
    }

    /// <summary>
    /// The climb a block needs: from its top, up until its column (its grown footprint) has
    /// <c>clearBand</c> metres of air. <paramref name="buried"/> is how deep its top is under the
    /// highest solid cell in that column right above it.
    /// </summary>
    static float ClimbFor(Vector3 lo, Vector3 hi, CapitalRules.LiftoffData rules, CellCheck check, out float buried)
    {
        buried = 0f;
        TInt3 a = TInt3.Floor(lo), z = TInt3.Floor(hi);
        int top = (int)MathF.Floor(hi.Y);
        int band = (int)MathF.Ceiling(rules.ClearBand);
        int limit = top + (int)MathF.Ceiling(rules.MaxClimb) + band + 1;
        int clearRun = 0, lastSolid = int.MinValue;
        for (int y = top; y <= limit; y++)
        {
            bool solid = false;
            for (int zz = a.Z; zz <= z.Z && !solid; zz++)
            for (int x = a.X; x <= z.X && !solid; x++)
                solid = check(new TInt3(x, y, zz)) != Verdict.AlreadyAir;
            if (solid)
            {
                lastSolid = y;
                clearRun = 0;
            }
            else if (++clearRun >= band) break;
        }
        if (lastSolid == int.MinValue) return rules.MinClimb;
        buried = MathF.Max(0f, lastSolid + 1 - hi.Y);
        // Climb until the block's top clears the highest cell found, plus the band.
        return MathF.Max(rules.MinClimb, lastSolid + 1 - hi.Y + rules.ClearBand);
    }

    /// <summary>A block's box grown to its sides and over it by a margin; its underside stays its own.</summary>
    static BlockBox Over(BlockBox b, float margin) =>
        new(b.Center + Vector3.Transform(Vector3.UnitY, b.Rotation) * (margin * 0.5f), b.Rotation, b.Half + new Vector3(margin, margin * 0.5f, margin));

    /// <summary>
    /// The bed a lowest block lies in: the middles of the cells any of which reaches past its underside, and of those one farther out to its sides. Dug ground is drawn
    /// rounded off where a floor meets a wall, up to a cell out from the wall, so with the wall's foot any nearer the ground would still stand in the block.
    /// </summary>
    static BlockBox Bed(BlockBox b)
    {
        // How far a cell reaches from its middle along each of the block's own axes.
        float Reach(Vector3 axis)
        {
            Vector3 n = Vector3.Abs(Vector3.Transform(axis, b.Rotation));
            return (n.X + n.Y + n.Z) * 0.5f;
        }
        // (A hair up: a cell whose top only touches the underside stays, and the one over it goes.)
        return new(b.Center + Vector3.Transform(Vector3.UnitY, b.Rotation) * (0.01f - b.Half.Y), b.Rotation,
            new Vector3(b.Half.X + 3f * Reach(Vector3.UnitX), Reach(Vector3.UnitY), b.Half.Z + 3f * Reach(Vector3.UnitZ)));
    }

    /// <summary>The world box around a block's box, grown by a margin.</summary>
    public static (Vector3 lo, Vector3 hi) Bounds(BlockBox b, float margin)
    {
        Vector3 half = b.Half + new Vector3(margin);
        Vector3 ex = Vector3.Transform(new Vector3(half.X, 0, 0), b.Rotation);
        Vector3 ey = Vector3.Transform(new Vector3(0, half.Y, 0), b.Rotation);
        Vector3 ez = Vector3.Transform(new Vector3(0, 0, half.Z), b.Rotation);
        var extent = new Vector3(
            MathF.Abs(ex.X) + MathF.Abs(ey.X) + MathF.Abs(ez.X),
            MathF.Abs(ex.Y) + MathF.Abs(ey.Y) + MathF.Abs(ez.Y),
            MathF.Abs(ex.Z) + MathF.Abs(ey.Z) + MathF.Abs(ez.Z));
        return (b.Center - extent, b.Center + extent);
    }

    /// <summary>
    /// Does a point (in the box's own frame) lie in the box anywhere along a climb of
    /// <paramref name="height"/> in direction <paramref name="dir"/>? The box moves, so test the
    /// point moving the other way: p − t·dir in the box for some t in [0, height].
    /// </summary>
    static bool SweptHits(Vector3 p, Vector3 dir, Vector3 half, float height)
    {
        float t0 = 0f, t1 = height;
        for (int i = 0; i < 3; i++)
        {
            float pi = i == 0 ? p.X : i == 1 ? p.Y : p.Z;
            float di = i == 0 ? dir.X : i == 1 ? dir.Y : dir.Z;
            float hi = i == 0 ? half.X : i == 1 ? half.Y : half.Z;
            if (MathF.Abs(di) < Epsilon)
            {
                if (MathF.Abs(pi) > hi) return false;
                continue;
            }
            float a = (pi - hi) / di, b = (pi + hi) / di;
            if (a > b) (a, b) = (b, a);
            t0 = MathF.Max(t0, a);
            t1 = MathF.Min(t1, b);
            if (t0 > t1) return false;
        }
        return true;
    }
}
