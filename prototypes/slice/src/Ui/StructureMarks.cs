using System.Collections.Generic;
using Godot;
using GalHack.Structures;
using PhysicsSandbox.Bridges;
using Slice.Surface;
using Slice.Vessels;

namespace Slice.Ui;

/// <summary>
/// Which structures of ours are marked on a world, and where: every structure of ours with a core, at its core, under its own
/// structure's name (owner, 16 Dec: the bunker is a core marker like any other; it moves with the structure). The HUD, the compass
/// and both maps read this one source, so they can't disagree. It is the structures part of the marker source (T4.6's
/// <c>Markers(world, viewer)</c>, the "Builds" row), which takes this in as it is.
/// </summary>
public static class StructureMarks
{
    /// <summary>One structure's marker: the structure, its name, and its core's place in the world's own frame.</summary>
    public readonly record struct Mark(Vessel Vessel, string Name, Vector3 At);

    /// <summary>Marked: ours, with a core (a wreck, or a structure whose core is gone, is nobody's and has no marker).</summary>
    public static bool Is(Vessel v) => v.IsPlayers && v.Structure.Core != null;

    /// <summary>The structures of ours marked on <paramref name="world"/>, each at its core.</summary>
    public static IEnumerable<Mark> Of(SurfaceZone world)
    {
        foreach (Vessel v in world.Vessels)
            if (Is(v) && v.Structure.Core is Int3 core)
                yield return new Mark(v, v.Name, v.ToWorld(StructureBridge.CellCenter(v.Structure, core)));
    }
}
