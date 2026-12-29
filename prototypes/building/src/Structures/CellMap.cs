using System.Collections.Generic;
using System.Linq;

namespace GalHack.Structures;

/// <summary>
/// A structure's cells as air and light meet them, as they stood when it was taken: plain data, so a worker reads it (the rooms, the
/// light) while the structure goes on changing. Its chunks' parts are counted once and shared (<see cref="Chunk.Counted"/>): taking one
/// costs the chunks changed since the last.
/// </summary>
public sealed class CellMap
{
    /// <summary>The faces a cell seals against air (a bit a <see cref="Dir"/>), whether it stops light (a whole, opaque block or a shut door), and whether it is a door's.</summary>
    public const byte Seals = 0x3f, StopsLight = 0x40, Door = 0x80;

    public readonly int Count;
    public readonly Int3 Min, Max;
    public readonly float CellSize;

    /// <summary>The cells its held force fields stand in: they seal and cover like a wall (<see cref="Structure.HeldCells"/>).</summary>
    public readonly Int3[] Held;

    /// <summary>The anchors of its open doors on their way shut (<see cref="Structure.Shutting"/>): they let no light through.</summary>
    public readonly HashSet<Int3> Shutting;

    /// <summary>Its open doors hold the air (<see cref="Structure.DoorFields"/>).</summary>
    public readonly bool DoorFields;

    readonly Part[] _parts;

    public CellMap(Structure s)
    {
        Count = s.Count;
        CellSize = s.Grid.CellSize;
        DoorFields = s.DoorFields;
        Held = s.HeldCells().ToArray();
        Shutting = new(s.Shutting);
        if (Count > 0) (Min, Max) = s.Bounds();
        _parts = s.Chunks.Select(c => c.Value.Counted((s, c.Key), Read)).ToArray();
    }

    /// <summary>Every occupied cell, with the faces it seals, whether it stops light and whether it is a door's.</summary>
    public IEnumerable<(Int3 Cell, byte Is)> Cells()
    {
        foreach (Part part in _parts)
            for (int i = 0; i < part.Cells.Length; i++) yield return (part.Origin + Chunk.At(part.Cells[i]), part.Is[i]);
    }

    /// <summary>Its occupied cells a chunk of them at a time, each with its chunk's first cell.</summary>
    public IEnumerable<(Int3 Origin, IEnumerable<Int3> Cells)> ByChunk() => _parts.Select(p => (p.Origin, p.Cells.Select(i => p.Origin + Chunk.At(i))));

    /// <summary>The cells light gets into but can't pass every side of, with the sides it can't (a bit a <see cref="Dir"/>).</summary>
    public IEnumerable<(Int3 Cell, byte Shut)> ShutSides() => _parts.SelectMany(p => p.Sides);

    /// <summary>The cells of its open doors, with the faces each would seal shut, and the door's anchor.</summary>
    public IEnumerable<(Int3 Cell, byte Shut, Int3 Anchor)> OpenDoors() => _parts.SelectMany(p => p.Doors);

    sealed record Part(Int3 Origin, ushort[] Cells, byte[] Is, (Int3 Cell, byte Shut)[] Sides, (Int3 Cell, byte Shut, Int3 Anchor)[] Doors);

    static Part Read(Chunk chunk, (Structure S, Int3 Key) from)
    {
        Structure s = from.S;
        Int3 origin = Structure.ChunkOrigin(from.Key);
        var is_ = new byte[chunk.Filled.Length];
        var sides = new List<(Int3, byte)>();
        var doors = new List<(Int3, byte, Int3)>();
        for (int i = 0; i < is_.Length; i++)
        {
            Block b = chunk.Cells[chunk.Filled[i]];
            bool door = s.TypeOf(b).IsDoor;
            is_[i] = s.Catalogue.SealMask(b);
            byte light = s.Catalogue.LightMask(b);
            if (s.IsSolid(b) && (door || (light & StopsLight) != 0)) is_[i] |= StopsLight;
            else if ((light & Seals) != 0) sides.Add((origin + Chunk.At(chunk.Filled[i]), (byte)(light & Seals)));
            if (door) is_[i] |= Door;
            if (!door || !b.Open) continue;
            Int3 p = origin + Chunk.At(chunk.Filled[i]);
            Int3 anchor = p + b.ToAnchor;
            b.Flags &= ~BlockFlags.Open;
            doors.Add((p, s.Catalogue.SealMask(b), anchor));
        }
        return new Part(origin, chunk.Filled, is_, sides.ToArray(), doors.ToArray());
    }
}
