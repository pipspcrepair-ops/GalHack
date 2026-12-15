using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using Godot;
using Slice.Start;

namespace Slice.Vessels;

public sealed partial class Vessel
{
    /// <summary>
    /// Its cryopods, one for each cryopod block on it, by anchor: the one registry of pods, a start bunker's and a built one alike, each
    /// with its ID (its structure's and its cell), found through the worlds in play (<see cref="Slice.Game.Game.Pod"/>).
    /// </summary>
    public readonly SortedDictionary<Int3, CryoPod> Pods = new(CellOrder);

    /// <summary>
    /// A pod for every cryopod block on it, as it is set down (built, from a blueprint, spawned, put back from its record) and after
    /// every edit; and a pod whose block is gone (taken down, destroyed, cut away) freed, any sleeper's home on it with it (owner, 4 Dec:
    /// Home is the structure holding your home cryopod).
    /// </summary>
    void RefreshPods(Node3D at)
    {
        var present = new HashSet<Int3>();
        foreach (var (cell, b) in Structure.Blocks())
        {
            if (!Structure.TypeOf(b).IsCryopod) continue;
            present.Add(cell);
            if (!Pods.ContainsKey(cell)) Pods[cell] = CryoPod.On(this, cell, at);
        }
        foreach (Int3 gone in Pods.Keys.Where(c => !present.Contains(c)).ToList())
        {
            CryoPod pod = Pods[gone];
            Pods.Remove(gone);
            pod.QueueFree();
            Zone.Game?.PodFreed(pod.Id);
        }
    }
}
