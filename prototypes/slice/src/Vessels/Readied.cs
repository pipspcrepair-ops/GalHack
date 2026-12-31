using System.Collections.Generic;
using GalHack.Physics;
using GalHack.Structures;
using PhysicsSandbox.Bridges;
using Slice.Surface;

namespace Slice.Vessels;

/// <summary>
/// What standing a structure up asks of every block in it, worked out ahead on a worker, before it is in play: its collision and the daylight in it, its weight and its cells as light
/// and air meet them, which its chunks remember till their blocks change, and whether it holds together; and the rooms of one with a core, asked for as it stands up. On the main thread it was 50 ms for a crashed freighter of 37,000 blocks and 160 for one of 110,000.
/// </summary>
public sealed record Readied(List<ChunkColliders> Colliders, StructureSky Day, (RoomReport Of, int At) Rooms)
{
    public static Readied Of(Structure s)
    {
        StructureBridge.Mass(s);
        Connectivity.Know(s);
        var cells = new CellMap(s);
        return new(StructureBridge.Colliders(s), new StructureSky().Flood(cells), s.Core == null ? default : (GalHack.Structures.Rooms.Detect(cells), s.Openings));
    }
}
