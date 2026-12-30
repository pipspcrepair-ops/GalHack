using System.Collections.Generic;
using System.Linq;
using GalHack.Orrery;
using GalHack.Structures;
using Godot;
using Slice.Orbit;
using Slice.Vessels;

namespace Slice.Game;

/// <summary>
/// The holo-tables: over each holo-table block of the zone's structures, the shared table's light (emitter, column, the system
/// you are in, its rim), reading the one orrery of the system (<see cref="SystemOrrery"/>). Its structure is its carrier: E on a
/// world of it sets the jump target, the map's one target; E on its pedestal is the jump key for the structure it stands in.
/// </summary>
public partial class Game
{
    public const string HoloTableFunction = "holo-table";

    SystemOrrery _orrery;
    readonly Dictionary<Vessel, (int Version, List<(Int3 At, HoloTable Table)> Tables)> _tables = new();

    /// <summary>Every holo-table up now, with its structure.</summary>
    public IEnumerable<(Vessel Carrier, HoloTable Table)> HoloTables =>
        _tables.SelectMany(kv => kv.Value.Tables.Select(t => (kv.Key, t.Table)));

    /// <summary>One table made and let go while the game loads: the first of a session has the hologram's shader to read and compile, 25 to 130 ms of the frame a ship with one is set down in.</summary>
    void WarmTables()
    {
        var table = new HoloTable { Name = "HoloTable", Map = _orrery ??= new SystemOrrery(this), Pedestal = false, Game = this };
        AddChild(table);
        table.QueueFree();
    }

    /// <summary>Each structure's tables, redone when it changed: one per holo-table block, hung under its drawn structure.</summary>
    void KeepHoloTables()
    {
        foreach (Vessel gone in _tables.Keys.Where(v => !IsInstanceValid(v.View)).ToList()) _tables.Remove(gone);
        foreach (Vessel v in Zone.Vessels)
        {
            if (v.View == null || _tables.TryGetValue(v, out var had) && had.Version == v.Structure.Version) continue;
            var now = new List<(Int3, HoloTable)>();
            Structure s = v.Structure;
            foreach (var (p, b) in s.Devices())
            {
                if (s.TypeOf(b).Function != HoloTableFunction) continue;
                var kept = had.Tables?.FirstOrDefault(t => t.At.Equals(p) && IsInstanceValid(t.Table));
                if (kept?.Table is HoloTable same) { now.Add((p, same)); continue; }
                now.Add((p, Hang(v, p, b)));
            }
            foreach (var (_, t) in had.Tables ?? new()) if (!now.Any(n => n.Item2 == t) && IsInstanceValid(t)) t.QueueFree();
            _tables[v] = (s.Version, now);
        }
    }

    /// <summary>A table's light on its block: the block's foot, its front (-z, where it is used) the table's near side.</summary>
    HoloTable Hang(Vessel v, Int3 at, Block b)
    {
        _orrery ??= new SystemOrrery(this);
        Structure s = v.Structure;
        float cell = s.Grid.CellSize;
        System.Numerics.Vector3 foot = s.PointOf(at, b, new System.Numerics.Vector3(0, -0.5f, 0)) * cell;
        Mat3 m = Orientations.Matrix(b.Rot);
        static Vector3 G(System.Numerics.Vector3 n) => new(n.X, n.Y, n.Z);
        var table = new HoloTable
        {
            Name = "HoloTable", Map = _orrery, Pedestal = false, Game = this,
            Transform = new Transform3D(new Basis(-G(m.X.ToVector3()), G(m.Y.ToVector3()), -G(m.Z.ToVector3())), G(foot)),
        };
        v.View.AddChild(table);
        return table;
    }

    /// <summary>The world of a holo-table under the look within reach, if any: what E would pick.</summary>
    (HoloTable Table, OrreryBody Body)? ChartAimed(Vector3 eye, Vector3 dir)
    {
        foreach (var (_, t) in HoloTables)
            if (t.GlobalPosition.DistanceTo(eye) < UseReach + HoloTable.TableRadius && t.Pick(eye, dir) is { } body) return (t, body);
        return null;
    }

    /// <summary>The structure a holo-table stands in.</summary>
    Vessel CarrierOf(HoloTable table) => HoloTables.FirstOrDefault(t => t.Table == table).Carrier;
}
