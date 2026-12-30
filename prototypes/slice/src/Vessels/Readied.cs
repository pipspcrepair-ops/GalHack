using System.Collections.Generic;
using GalHack.Physics;
using GalHack.Structures;
using PhysicsSandbox.Bridges;
using Slice.Surface;

namespace Slice.Vessels;

/// <summary>
/// What standing a structure up asks of every block in it, worked out ahead on a worker, before it is in play: its collision and the daylight in it, and its weight and its cells as light
/// and air meet them, which its chunks remember till their blocks change. On the main thread it was 50 ms for a crashed freighter of 37,000 blocks and 160 for one of 110,000.
/// </summary>
public sealed record Readied(List<ChunkColliders> Colliders, StructureSky Day)
{
    public static Readied Of(Structure s)
    {
        StructureBridge.Mass(s);
        return new(StructureBridge.Colliders(s), new StructureSky().Flood(new CellMap(s)));
    }
}
