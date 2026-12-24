using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Terrain;
using Godot;
using Planets.Gen;
using Slice.Game;
using Slice.Items;
using Slice.Surface;
using TerrainDigging.Terrain;

namespace Slice.Player;

/// <summary>
/// Wearing the ground a pulse at a time, as the Sleeper tool's beam does and a vessel's drills and mining lasers do: a pulse
/// wears the cell at its centre, and less the cells about it, and what the ground gives trickles in by the share of each cell
/// worn (an ore cell its ore, rock its stone). A cell worn through is dug out (the terrain store holds a cell whole, so the
/// ground sinks a cell at a time). Bedrock and anchored ground are passed by. It remembers the wear on the cells it has touched,
/// and, item by item, how far what it has paid in whole items differs from what it has earned: each payment is rounded to the
/// nearest whole and the difference carried, so what it pays never strays half an item from what was earned (a quarter share of
/// a tree worth three pays one).
/// </summary>
public sealed class GroundWork
{
    /// <summary>The world it works, read on every use (a sleeper or a vessel goes on to another world with it).</summary>
    readonly Func<SurfaceZone> _world;
    SurfaceZone _zone => _world();
    readonly SliceRules.ToolRules _rules;
    readonly SliceRules.MaterialRules _yields;

    /// <summary>Work done on each cell touched but not yet taken (damage units), with when it last was.</summary>
    readonly Dictionary<Int3, (float Hurt, double At)> _cellHurt = new();
    /// <summary>What was earned less what was paid, by item: within half an item either way.</summary>
    readonly Dictionary<string, double> _pool = new(StringComparer.Ordinal);
    double _clock;

    public GroundWork(Func<SurfaceZone> world)
    {
        _world = world;
        SliceRules rules = world().Data.Rules; // (the game's rules: the same in every world)
        _rules = rules.Tool;
        _yields = rules.Materials;
    }

    /// <summary>What has been earned and not paid (less what was paid ahead of being earned), of one item or all told.</summary>
    public double Owed(string id = null) => id == null ? _pool.Values.Sum() : _pool.GetValueOrDefault(id);

    /// <summary>Worn cells still remembered.</summary>
    public int Chipped => _cellHurt.Count;

    /// <summary>The raw item a deposit kind gives (shared/Items' deposit field).</summary>
    public ItemDef OreOf(DepositKind kind) => SliceItems.OreFor(_zone.Data.Items, kind.ToString());

    /// <summary>The work a cell takes to dig out; an ore's by its hardness (owner, 23 Dec: ore is slower to mine than soil, "depending on the hardness of ore").</summary>
    float DurabilityOf(CellMaterial m, ItemDef ore) => m switch
    {
        CellMaterial.Soil => _rules.Durability.Soil,
        CellMaterial.Rock => _rules.Durability.Rock,
        CellMaterial.DeepRock => _rules.Durability.DeepRock,
        CellMaterial.Ore when ore != null => (float)_zone.Data.Deposits.Hardness(ore.Id),
        _ => _rules.Durability.Rock,
    };

    /// <summary>Earns a share of something: whole items go to <paramref name="give"/> as the fractions add up, and are counted in <paramref name="got"/>.</summary>
    public void Earn(string id, double amount, Action<string, int> give, SortedDictionary<string, int> got = null)
    {
        int whole = Settle(id, amount);
        if (whole <= 0) return;
        give(id, whole);
        if (got != null) got[id] = got.GetValueOrDefault(id) + whole;
    }

    /// <summary>The whole items earning <paramref name="amount"/> pays now (the nearest whole to it and what is carried), the rest carried.</summary>
    public int Settle(string id, double amount)
    {
        double have = _pool.GetValueOrDefault(id) + amount;
        int whole = (int)Math.Floor(have + 0.5 + 1e-9);
        _pool[id] = have - whole;
        return whole;
    }

    /// <summary>
    /// Whether a tool working from <paramref name="from"/> reaches the whole of a cell: its middle within <paramref name="reach"/> less
    /// half a cell, so the face it leaves when dug out stands no farther than its reach.
    /// </summary>
    public static bool Within(Int3 cell, Vector3 from, float reach) =>
        new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f).DistanceTo(from) <= reach - 0.5f;

    /// <summary>
    /// One pulse at <paramref name="target"/>: <paramref name="power"/> damage at the centre, less out to <paramref name="radius"/> cells;
    /// what the worn cells give goes to <paramref name="give"/> (and <paramref name="got"/>). The cells worn through are dug out together.
    /// A tool digs only within its reach (owner, 15 Dec): no cell, the target's included, that is not <see cref="Within"/> it of
    /// <paramref name="from"/>, so a pit never goes deeper than what dug it reaches, and what lies in it is still in reach.
    /// </summary>
    public PlanetEdit Wear(Int3 target, float power, float radius, Vector3 from, float reach, Action<string, int> give, SortedDictionary<string, int> got = null)
    {
        Ground terrain = _zone.Planet.Terrain;
        _clock += _rules.DigInterval;
        var finished = new List<Int3>();
        foreach (Int3 cell in ChunkStore.SphereCells(target, radius))
        {
            CellMaterial m = terrain.Material(cell);
            if (m is CellMaterial.Air or CellMaterial.Bedrock || terrain.Check(cell, EditKind.Tool) != Verdict.Removable) continue;
            if (!Within(cell, from, reach)) continue;
            float d = new Vector3(cell.X - target.X, cell.Y - target.Y, cell.Z - target.Z).Length();
            float weight = d < 0.01f ? 1f : 0.8f * (1f - d / (1.2f * radius));
            if (weight <= 0f) continue;
            ItemDef ore = m == CellMaterial.Ore ? OreOf(_zone.Planet.Source.OreKindAt(cell)) : null;
            float durability = DurabilityOf(m, ore), hurt = _cellHurt.TryGetValue(cell, out var h) ? h.Hurt : 0f;
            float dealt = MathF.Max(0f, MathF.Min(power * weight, durability - hurt));
            double share = dealt / durability;
            if (ore != null) Earn(ore.Id, _yields.OrePerCell * share, give, got);
            else if (m is CellMaterial.Rock or CellMaterial.DeepRock && _yields.StonePerRockCell > 0) Earn("stone", _yields.StonePerRockCell * share, give, got);
            hurt += power * weight;
            if (hurt >= durability) { finished.Add(cell); _cellHurt.Remove(cell); }
            else _cellHurt[cell] = (hurt, _clock);
        }
        // Forget cells nobody has worked for a while, so the memory stays small.
        if (_cellHurt.Count >= 400)
            foreach (Int3 c in _cellHurt.Where(kv => _clock - kv.Value.At > 30.0).Select(kv => kv.Key).ToList()) _cellHurt.Remove(c);
        return finished.Count > 0 ? _zone.Edits.DigCells(finished) : new PlanetEdit(EditKind.Tool);
    }
}
