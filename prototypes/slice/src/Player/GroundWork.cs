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
/// and what it has earned short of a whole item, which it pays out as whole items as the fractions add up.
/// </summary>
public sealed class GroundWork
{
    readonly SurfaceZone _zone;
    readonly SliceRules.ToolRules _rules;
    readonly SliceRules.MaterialRules _yields;

    /// <summary>Work done on each cell touched but not yet taken (damage units), with when it last was.</summary>
    readonly Dictionary<Int3, (float Hurt, double At)> _cellHurt = new();
    /// <summary>Resources earned in fractions, paid out as whole items as they add up.</summary>
    readonly Dictionary<string, double> _pool = new(StringComparer.Ordinal);
    double _clock;

    public GroundWork(SurfaceZone zone)
    {
        _zone = zone;
        _rules = zone.Data.Rules.Tool;
        _yields = zone.Data.Rules.Materials;
    }

    /// <summary>What has been earned and is not yet a whole item, all told.</summary>
    public double Owed => _pool.Values.Sum();

    /// <summary>Worn cells still remembered.</summary>
    public int Chipped => _cellHurt.Count;

    /// <summary>The raw item a deposit kind gives (shared/Items' deposit field).</summary>
    public ItemDef OreOf(DepositKind kind) => SliceItems.OreFor(_zone.Data.Items, kind.ToString());

    float DurabilityOf(CellMaterial m) => m switch
    {
        CellMaterial.Soil => _rules.Durability.Soil,
        CellMaterial.Rock => _rules.Durability.Rock,
        CellMaterial.DeepRock => _rules.Durability.DeepRock,
        CellMaterial.Ore => _rules.Durability.Ore,
        _ => _rules.Durability.Rock,
    };

    /// <summary>Earns a share of something: whole items go to <paramref name="give"/> as the fractions add up, and are counted in <paramref name="got"/>.</summary>
    public void Earn(string id, double amount, Action<string, int> give, SortedDictionary<string, int> got = null)
    {
        double have = _pool.GetValueOrDefault(id) + amount;
        int whole = (int)Math.Floor(have + 1e-9);
        _pool[id] = have - whole;
        if (whole <= 0) return;
        give(id, whole);
        if (got != null) got[id] = got.GetValueOrDefault(id) + whole;
    }

    /// <summary>
    /// One pulse at <paramref name="target"/>: <paramref name="power"/> damage at the centre, less out to <paramref name="radius"/> cells;
    /// what the worn cells give goes to <paramref name="give"/> (and <paramref name="got"/>). The cells worn through are dug out together.
    /// </summary>
    public PlanetEdit Wear(Int3 target, float power, float radius, Action<string, int> give, SortedDictionary<string, int> got = null)
    {
        Ground terrain = _zone.Planet.Terrain;
        _clock += _rules.DigInterval;
        var finished = new List<Int3>();
        foreach (Int3 cell in ChunkStore.SphereCells(target, radius))
        {
            CellMaterial m = terrain.Material(cell);
            if (m is CellMaterial.Air or CellMaterial.Bedrock || terrain.Check(cell, EditKind.Tool) != Verdict.Removable) continue;
            float d = new Vector3(cell.X - target.X, cell.Y - target.Y, cell.Z - target.Z).Length();
            float weight = d < 0.01f ? 1f : 0.8f * (1f - d / (1.2f * radius));
            if (weight <= 0f) continue;
            float durability = DurabilityOf(m), hurt = _cellHurt.TryGetValue(cell, out var h) ? h.Hurt : 0f;
            float dealt = MathF.Max(0f, MathF.Min(power * weight, durability - hurt));
            double share = dealt / durability;
            if (m == CellMaterial.Ore && OreOf(_zone.Planet.Source.OreKindAt(cell)) is ItemDef item) Earn(item.Id, _yields.OrePerCell * share, give, got);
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
