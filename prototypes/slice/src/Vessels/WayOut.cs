using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using Structure = GalHack.Structures.Structure;

namespace Slice.Vessels;

/// <summary>
/// The way out of a door that leads outside: straight on from it, through none of the structure's own blocks. Outside begins past the last of them under or over it. From there it is level for
/// <see cref="LevelOut"/>, then goes up a slope anybody walks, by the ground's own cells, a metre each.
/// </summary>
internal sealed class WayOut
{
    /// <summary>How far past the base's last block a way out is level, and how far from there it goes on up at the most, m.</summary>
    public const float LevelOut = 3f, SlopeOut = 12f;

    /// <summary>Half a ground cell, m: one goes by its middle.</summary>
    const float HalfCell = 0.5f;

    /// <summary>The door's lowest row and its highest, the first cell of its foot, and how many of them it is wide.</summary>
    public int Foot, High, Wide;
    public Int3 First, Way, Across;
    public float Cell;

    /// <summary>The cells of its foot that lead straight out.</summary>
    public HashSet<Int3> Going;

    /// <summary>How many cells out it is level, and how many it is long at the most.</summary>
    public int Level, Most;

    /// <summary>Every way out of a structure, by either side of each of its doors.</summary>
    public static IEnumerable<WayOut> Of(Structure s) =>
        from b in s.Blocks().Where(b => s.TypeOf(b.block).IsDoor).ToList()
        from face in new[] { Dir.PosZ, Dir.NegZ }
        let way = Orientations.ToWorld(b.block.Rot, face).Vec()
        where way.Y == 0
        let w = From(s, s.CellsOf(b.pos, b.block).ToList(), way)
        where w != null
        select w;

    /// <summary>The way out on one side of a door; null where it leads into a room, or on to another door.</summary>
    static WayOut From(Structure s, List<Int3> door, Int3 way)
    {
        float cell = s.Grid.CellSize;
        var w = new WayOut { Foot = door.Min(c => c.Y), High = door.Max(c => c.Y), Way = way, Across = new Int3(way.Z, 0, way.X), Cell = cell };
        w.Going = door.Where(c => c.Y == w.Foot).ToHashSet();
        (w.Wide, w.First) = (w.Going.Count, w.Going.MinBy(c => Int3.Dot(c, w.Across)));
        var (min, max) = s.Bounds();
        bool Stops(Int3 c) => s.TryGet(c, out Block b) && s.TypeOf(b) is var t && (t.IsDoor || t.Collide != Collide.None);
        bool Open(Int3 c) => Enumerable.Range(w.Foot, Math.Min(w.High - w.Foot + 1, 2)).All(y => !Stops(new Int3(c.X, y, c.Z)));
        int last = 0;
        for (int k = 1; ; k++)
        {
            w.Going.RemoveWhere(c => !Open(c + way * k));
            if (w.Going.Count == 0) return null;
            Int3 row = w.First + way * k;
            if (row.X < min.X || row.X > max.X || row.Z < min.Z || row.Z > max.Z) break;
            if (w.Going.Any(c => Enumerable.Range(min.Y, max.Y - min.Y + 1).Any(y => s.Has(new Int3(c.X + way.X * k, y, c.Z + way.Z * k))))) last = k;
        }
        w.Level = last + (int)MathF.Ceiling(LevelOut / cell);
        w.Most = w.Level + (int)(SlopeOut / cell);
        return w;
    }

    /// <summary>
    /// The height of its floor in each cell out from the door, where the earth has to go for it: null where none stands more than half a metre over the door's foot. It goes on up till no more of a
    /// ground cell is over it than leaves a bank of half a metre to one and a half, a jump at the most. Against a hill that rises as steeply as it does or more (<paramref name="steep"/>) it never
    /// gets there, and only its level part is dug.
    /// </summary>
    /// <param name="sill">The height of the door's foot.</param>
    /// <param name="ground">The height of the ground as the world made it, by the structure's own cells (x and z).</param>
    public List<float> Floors(float sill, Func<float, float, float> ground, out bool steep)
    {
        steep = false;
        if (!Dug(sill, ground)) return null;
        var floors = Enumerable.Repeat(MathF.Floor(sill + 0.2f), Level).ToList();
        bool Under(int k) => Going.Max(c => ground(c.X + Way.X * k, c.Z + Way.Z * k)) - floors[^1] > 1f + HalfCell;
        int k = Level + 1;
        for (float on = 0f; k <= Most && Under(k); k++)
            floors.Add(floors[^1] + ((on = on > 0.99f ? Cell : on + Cell) > 0.99f ? 1f : 0f));
        steep = k > Most && Under(k);
        if (steep) floors.RemoveRange(Level, floors.Count - Level);
        return floors;
    }

    bool Dug(float sill, Func<float, float, float> ground) =>
        Enumerable.Range(1, Level).Any(k => Going.Any(c => ground(c.X + Way.X * k, c.Z + Way.Z * k) > sill + HalfCell));

    /// <summary>
    /// Whether somebody has to crouch to get through the door: of the earth over its foot, half a metre can't be dug, and what stays of it in the doorway leaves less than their height under the lintel.
    /// (The parameters are <see cref="Floors"/>' own.)
    /// </summary>
    public bool Crouched(float sill, Func<float, float, float> ground)
    {
        float head = (High - Foot + 1) * Cell - Player.Survivor.Height, body = Player.Survivor.Radius / Cell, least = float.MaxValue;
        if (head >= HalfCell) return false;
        bool dug = Dug(sill, ground);
        // By the best way through it: what is left at its outer face and, sloping up to the next metre of ground, half their own width out of it.
        for (float s = body; s <= Wide - body + 0.01f; s += 0.25f)
        {
            float Stays(float o)
            {
                float over = ground(First.X + Across.X * (s - 0.5f) + Way.X * (0.5f + o), First.Z + Across.Z * (s - 0.5f) + Way.Z * (0.5f + o)) - sill;
                return dug && over > HalfCell ? 0f : over;
            }
            float at = Stays(0f);
            least = MathF.Min(least, MathF.Max(at, at + (Stays(1f / Cell) - at) * body * Cell));
        }
        return least > head;
    }
}
