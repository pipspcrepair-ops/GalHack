using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace GalHack.Structures;

public sealed class DamageReport
{
    public int BlocksHit;
    public float Dealt;
    public readonly List<(Int3 pos, Block block)> Destroyed = new();
    public readonly List<Structure> Wrecks = new();
}

/// <summary>
/// One block taking a hit, for whoever draws it. <see cref="Point"/> is on the block in cell units
/// and <see cref="Outward"/> faces the way the hit came from (zero when nobody knows).
/// </summary>
public readonly record struct BlockHit(Int3 Cell, float Dealt, float MaxHp, bool Destroyed, Vector3 Point, Vector3 Outward);

/// <summary>
/// Per-block hit points. Each hit loses the block's armour (a flat amount) and then its
/// resistance to the damage type. A block at zero is gone, and so is whatever it did: a
/// destroyed thruster no longer pushes. A device stops working before that, at a quarter of its
/// health (<see cref="Structure.Break"/>). Sections cut off from the core split into wrecks.
/// </summary>
public static class Damage
{
    /// <summary>The widest a crash spreads, in cells from where it struck.</summary>
    public const float MaxCrashRadius = 6f;

    public static float Effective(in BlockStats stats, DamageType type, float amount) =>
        MathF.Max(0f, amount - stats.Armor) * (1f - stats.Resist[type]);

    /// <summary>
    /// How far gone a block looks: 0 healthy, 1 scuffed, 2 cracked and dented, 3 holed. A live
    /// block with no hit points was placed by hand without any, not shot to nothing: it is whole.
    /// </summary>
    public static int Bucket(float hp, float maxHp)
    {
        if (hp <= 0f || maxHp <= 0f) return 0;
        float f = hp / maxHp;
        return f > 0.75f ? 0 : f > 0.5f ? 1 : f > 0.25f ? 2 : 3;
    }

    /// <summary>Damages one block. Does not split; call <see cref="Connectivity.SplitOff"/> after a volley.</summary>
    public static void Hit(Structure s, Int3 p, DamageType type, float amount, DamageReport report) =>
        Hit(s, p, type, amount, report, p.ToVector3(), Vector3.Zero);

    /// <summary>The same, knowing where it struck (cell units) and which way the hit came from, for sparks and marks. <paramref name="wear"/>: the points come off whole, armour and resistance never touch them.</summary>
    public static void Hit(Structure s, Int3 p, DamageType type, float amount, DamageReport report, Vector3 point, Vector3 outward, bool wear = false)
    {
        // A hit on any cell of a block spanning several goes to its anchor: one block, one pool of hit points.
        if (!s.TryGetBlock(p, out p, out Block b)) return;
        Apply(s, p, b, wear ? amount : Effective(s.StatsOf(b), type, amount), report, point, outward);
    }

    static void Apply(Structure s, Int3 p, Block b, float dealt, DamageReport report, Vector3 point, Vector3 outward)
    {
        report.BlocksHit++;
        if (dealt <= 0f) return;
        float max = s.MaxHp(b);
        float lost = MathF.Min(dealt, b.Hp);
        report.Dealt += lost;
        b.Hp -= dealt;
        bool gone = b.Hp <= 0f;
        s.NoteHit(new BlockHit(p, lost, max, gone, point, outward));
        if (!gone)
        {
            s.SetHp(p, b.Hp);
            return;
        }
        s.Destroy(p); // the whole block, every cell of it (a core takes its claim with it)
        report.Destroyed.Add((p, b));
    }

    /// <summary>
    /// A crash: <paramref name="hp"/> hit points of impact, poured into the blocks around where
    /// it struck (cell units), nearest hardest. It spreads wider the harder it is, in proportion
    /// to how tough the blocks there are. A crash isn't one round on one plate, so it isn't
    /// stopped by each block's flat armour; its kinetic resistance still counts. Does not split.
    /// <paramref name="into"/> is the unit direction into the structure from the point.
    /// </summary>
    public static void Crash(Structure s, Vector3 point, Vector3 into, float hp, DamageReport report)
    {
        if (s.Count == 0 || hp <= 0f) return;
        Vector3 centre = point + into * 0.5f;
        Int3 nearest = NearestBlock(s, centre);
        float distance = Vector3.Distance(nearest.ToVector3(), centre);
        // A foot or a gear leg can strike well away from any block: the nearest takes it.
        if (distance > 1.5f) centre = nearest.ToVector3();

        float radius = Math.Clamp(1.5f + MathF.Cbrt(hp / MathF.Max(1f, s.MaxHp(s.Get(nearest)))), 1.5f, MaxCrashRadius);
        // Keyed by anchor: a block spanning several cells takes its share once, as hard as its nearest cell.
        var struck = new Dictionary<Int3, float>();
        int r = (int)MathF.Ceiling(radius);
        Int3 c = Int3.Round(centre);
        for (int x = -r; x <= r; x++)
            for (int y = -r; y <= r; y++)
                for (int z = -r; z <= r; z++)
                {
                    Int3 q = c + new Int3(x, y, z);
                    if (!s.TryGet(q, out Block cell)) continue;
                    float d = Vector3.Distance(q.ToVector3(), centre);
                    if (d > radius) continue;
                    float weight = 1f - d / radius * 0.75f;
                    weight *= weight; // concentrated where it struck, so the worst of it shows there
                    Int3 anchor = q + cell.ToAnchor;
                    struck[anchor] = MathF.Max(weight, struck.GetValueOrDefault(anchor));
                }

        float total = struck.Values.Sum();
        foreach (var (q, weight) in struck)
        {
            Block b = s.Get(q);
            float dealt = hp * weight / total * (1f - s.StatsOf(b).Resist[DamageType.Kinetic]);
            Apply(s, q, b, dealt, report, q.ToVector3() - into * 0.5f, -into);
        }
    }

    /// <summary>The block nearest a point, the first of any as near; chunks farther off than one found are passed over whole.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)] // (compiled once, while loading: a loop first run long in play is compiled again there, in the tick that waits for it)
    static Int3 NearestBlock(Structure s, Vector3 point)
    {
        Int3 c = Int3.Round(point);
        if (s.Has(c)) return c;
        Int3 best = default;
        float closest = float.MaxValue;
        foreach (var (key, chunk) in s.Chunks)
        {
            Int3 origin = Structure.ChunkOrigin(key);
            Vector3 low = origin.ToVector3();
            if (Vector3.DistanceSquared(Vector3.Clamp(point, low, low + new Vector3(Chunk.Mask)), point) > closest) continue;
            foreach (ushort i in chunk.Filled)
            {
                Int3 p = origin + Chunk.At(i);
                float d = Vector3.DistanceSquared(p.ToVector3(), point);
                if (d >= closest) continue;
                closest = d;
                best = p;
            }
        }
        return best;
    }

    /// <summary>
    /// An explosion centred at a point in cell units, falling off evenly to a quarter at <paramref name="radius"/> cells and nothing past it, and stopped by what
    /// of the structure stands between (<see cref="BlastField"/>). Splits the structure afterwards.
    /// </summary>
    public static DamageReport Blast(Structure s, Vector3 centre, float radius, DamageType type, float amount)
    {
        var report = new DamageReport();
        BlastField field = BlastField.Fill(centre, radius, amount, p => Stands(s, Int3.Round(p), type));
        Blast(s, Struck(s, field, p => p, p => p), centre, type, report);
        report.Wrecks.AddRange(Connectivity.SplitOff(s));
        return report;
    }

    /// <summary>What the block in a cell takes off a blast going through it: its armour and its share, by the cell, of its hit points past its resistance. 0 where nobody would be stopped (nothing, an open door).</summary>
    public static float Stands(Structure s, Int3 cell, DamageType type)
    {
        if (!s.TryGetBlock(cell, out _, out Block b) || !s.IsSolid(b)) return 0f;
        BlockStats stats = s.StatsOf(b);
        Int3 size = s.TypeOf(b).Size;
        float hp = b.Hp > 0f ? b.Hp : s.MaxHp(b);
        return stats.Armor + hp / MathF.Max(0.01f, 1f - stats.Resist[type]) / Math.Max(1, size.X * size.Y * size.Z);
    }

    /// <summary>
    /// What a blast brings to each of a structure's blocks, by its anchor: at the middle of each of its cells, the share that comes to the cell of
    /// the field whose middle lies in it (one with none in it, as a turned structure's may be, what reaches its own middle), and the most of them. <paramref name="into"/>: the field's points in
    /// the structure's cells; <paramref name="from"/>: the other way.
    /// </summary>
    public static Dictionary<Int3, float> Struck(Structure s, BlastField field, Func<Vector3, Vector3> into, Func<Vector3, Vector3> from)
    {
        var struck = new Dictionary<Int3, float>();
        foreach (var (at, share) in field.Reached())
        {
            Int3 p = Int3.Round(into(at));
            if (s.TryGetBlock(p, out Int3 anchor, out _) && share * field.Falls(from(p.ToVector3())) is > 0f and var comes)
                struck[anchor] = MathF.Max(comes, struck.GetValueOrDefault(anchor));
        }
        int r = (int)MathF.Ceiling(field.Radius / s.Grid.CellSize);
        Int3 c = Int3.Round(into(field.Centre));
        Dictionary<Int3, float> missed = null;
        for (int x = -r; x <= r; x++)
            for (int y = -r; y <= r; y++)
                for (int z = -r; z <= r; z++)
                {
                    Int3 p = c + new Int3(x, y, z);
                    if (!s.TryGetBlock(p, out Int3 anchor, out _) || struck.ContainsKey(anchor) || field.At(from(p.ToVector3())) is not (> 0f and var comes)) continue;
                    missed ??= new();
                    missed[anchor] = MathF.Max(comes, missed.GetValueOrDefault(anchor));
                }
        if (missed != null) foreach (var (anchor, comes) in missed) struck[anchor] = comes;
        return struck;
    }

    /// <summary>A blast's harm to the blocks it reached (<see cref="Struck"/>), into a running report, without splitting (a frame's hits are split once, together): each block once, however many cells it spans.</summary>
    public static void Blast(Structure s, Dictionary<Int3, float> struck, Vector3 centre, DamageType type, DamageReport report)
    {
        foreach (var (p, amount) in struck)
        {
            Vector3 away = p.ToVector3() - centre;
            Hit(s, p, type, amount, report, p.ToVector3(), away.LengthSquared() > 1e-4f ? Vector3.Normalize(away) : Vector3.Zero);
        }
    }
}
