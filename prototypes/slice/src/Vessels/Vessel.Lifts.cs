using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Structures;

namespace Slice.Vessels;

/// <summary>
/// Its grav lifts (owner, 12 and 14 Dec): inside one, while the structure has power, there is no gravity, and whoever is in it moves
/// as in zero g (the jetpack's zero-g keys, Spaceflight.JetpackInZeroG). Power is the one switch: the zero g and the LEDs on the
/// lift's struts (which dim with the structure's power, StructureMesh.PowerSource) both follow <see cref="Powered"/>.
/// </summary>
public sealed partial class Vessel
{
    HashSet<Int3> _lifts;
    int _liftsVersion = -1;

    /// <summary>Whether a powered grav lift of it holds the body (its middle in a lift's cell): no gravity on it there.</summary>
    public bool Lifts(Body b)
    {
        if (b == Body) return false;
        if (_liftsVersion != Structure.Version)
        {
            _liftsVersion = Structure.Version;
            _lifts = Structure.Blocks().Where(x => !x.block.IsFiller && Structure.TypeOf(x.block).IsGravLift)
                .SelectMany(x => Structure.CellsOf(x.pos, x.block)).ToHashSet();
        }
        if (_lifts.Count == 0 || !Powered) return false;
        // Its middle in this structure's frame: riding it, its own; in the zone's world, from there; riding another, by where that puts it.
        System.Numerics.Vector3 local = b.Frame == Body ? b.CenterOfMassPosition : Body.ToLocal(b.Frame == null ? b.CenterOfMassPosition : b.WorldPosition);
        return _lifts.Contains(Int3.Round(local / Structure.Grid.CellSize));
    }
}
