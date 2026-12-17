using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using Godot;
using Slice.Player;
using Slice.Start;

namespace Slice.Vessels;

public sealed partial class Vessel
{
    /// <summary>
    /// Its cryopods, one for each cryopod block on it, by anchor: the one registry of pods, a start bunker's and a built one alike, each
    /// with its block's own ID (<see cref="BlockId"/>), found through the worlds in play (<see cref="Slice.Game.Game.Pod"/>).
    /// </summary>
    public readonly SortedDictionary<Int3, CryoPod> Pods = new(CellOrder);

    /// <summary>
    /// The ID of the block anchored here, kept in its structure's record of the block (<see cref="BlockRecord"/>): given it from its
    /// world's count the first time it is asked, as the block is set down, and from then on the block's wherever it goes (its section
    /// cut away, its structure kept in its record and put back). A block placed new, from a blueprint or a design too, has none till then.
    /// </summary>
    public ulong BlockId(Int3 anchor)
    {
        BlockRecord r = Structure.RecordAt(anchor);
        if (r.Id != 0) return r.Id;
        ulong id = Zone.Game.Worlds.Made(Zone);
        Structure.SetRecord(anchor, r with { Id = id });
        return id;
    }

    /// <summary>
    /// A pod for every cryopod block on it, under its block's ID, as it is set down (built, from a blueprint, spawned, put back from its
    /// record, cut away with its section) and after every edit; a pod whose block is gone, or has another in its place, is let go
    /// (<see cref="Slice.Game.Game.PodFreed"/>: freed, any sleeper's home on it with it, unless its block stands on another structure).
    /// </summary>
    void RefreshPods(Node3D at)
    {
        var present = new HashSet<Int3>();
        foreach (var (cell, b) in Structure.Devices())
        {
            if (!Structure.TypeOf(b).IsCryopod) continue;
            present.Add(cell);
            var id = new PodId(BlockId(cell));
            if (Pods.TryGetValue(cell, out CryoPod had) && had.Id == id)
            {
                had.Edited();
                continue;
            }
            if (had != null) LetGo(cell);
            Pods[cell] = CryoPod.On(this, cell, id, at);
        }
        foreach (Int3 gone in Pods.Keys.Where(c => !present.Contains(c)).ToList()) LetGo(gone);
    }

    void LetGo(Int3 cell)
    {
        CryoPod pod = Pods[cell];
        Pods.Remove(cell);
        pod.QueueFree();
        Zone.Game?.PodFreed(pod.Id);
    }
}
