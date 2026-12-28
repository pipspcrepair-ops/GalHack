using System;
using System.Collections.Generic;
using System.Linq;

namespace GalHack.Structures;

/// <summary>
/// What stood in a cell beside glass until harm destroyed it: a window block, as it stood, or anything else as the faces beside it that it
/// hid (a bit a <see cref="Dir"/> of its own).
/// </summary>
public readonly record struct Shattered(Block Glass, byte Hid)
{
    public bool IsGlass => !Glass.IsEmpty;
}

/// <summary>
/// The blocks beside glass that harm destroyed (owner, 22 Dec: "If shot out, it doesn't apply a new border"): a window's frame goes on as if
/// they stood, so a hole shot in it is bare. Kept with the structure and in its saves; one goes when anything is placed in its cell, and when
/// no glass is left that it was part of or beside.
/// </summary>
public sealed partial class Structure
{
    readonly Dictionary<Int3, Shattered> _shattered = new();

    public IReadOnlyDictionary<Int3, Shattered> ShatteredCells => _shattered;

    static IEnumerable<Int3> Round(Int3 p)
    {
        for (int i = 0; i < 27; i++) if (i != 13) yield return p + new Int3(i % 3 - 1, i / 3 % 3 - 1, i / 9 - 1);
    }

    bool GlassAt(Int3 p) => TryGet(p, out Block b) && !b.IsFiller && Catalogue.Types[b.Type] is { IsArmor: true, Transparent: true };

    /// <summary>
    /// Harm destroyed a block: its cells are cleared, but what is inside the structure still goes by them (<see cref="InsideSet"/>), and those
    /// beside glass are remembered. Taken out by hand, a block is only cleared.
    /// </summary>
    public void Destroy(Int3 anchor)
    {
        if (!TryGetBlock(anchor, out anchor, out Block b)) return;
        var stood = new List<(Int3 Cell, Block Block)>();
        foreach (Int3 c in CellsOf(anchor, b)) if (TryGet(c, out Block raw)) stood.Add((c, raw));
        bool glass = _panes > 0 || _shattered.Count > 0;
        Clear(anchor);
        foreach (var (c, _) in stood) Inside.Lose(c);
        if (!glass) return;
        bool Glazed(Int3 c) => GlassAt(c) || _shattered.TryGetValue(c, out Shattered was) && was.IsGlass;
        foreach (var (c, raw) in stood)
        {
            if (!raw.IsFiller && Catalogue.Types[raw.Type] is { IsArmor: true, Transparent: true })
            {
                if (Round(c).Any(Glazed)) _shattered[c] = new Shattered(raw with { Paint = default, Hp = 0f }, 0);
                continue;
            }
            byte hid = (byte)(Catalogue.OccludeMask(raw) & Dirs.All.Where(d => Glazed(c + d.Vec())).Aggregate(0, (m, d) => m | 1 << (int)d));
            if (hid != 0) _shattered[c] = new Shattered(default, hid);
        }
        ForgetLone();
    }

    /// <summary>Puts back what a save or another structure remembered of a cell; nothing where a block stands.</summary>
    public void Remember(Int3 p, Shattered was)
    {
        if (!Has(p)) _shattered[p] = was;
    }

    /// <summary>What is left of no standing glass is forgotten: every cell not joined to some, by others remembered.</summary>
    public void ForgetLone()
    {
        if (_shattered.Count == 0) return;
        var kept = new HashSet<Int3>(_shattered.Keys.Where(p => Round(p).Any(GlassAt)));
        var next = new Queue<Int3>(kept);
        while (next.TryDequeue(out Int3 p))
            foreach (Int3 q in Round(p)) if (_shattered.ContainsKey(q) && kept.Add(q)) next.Enqueue(q);
        foreach (Int3 p in _shattered.Keys.Where(p => !kept.Contains(p)).ToList()) _shattered.Remove(p);
    }
}
