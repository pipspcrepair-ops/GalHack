using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ShipHandling.Handling;

/// <summary>
/// A thruster. It pushes the ship along <see cref="Facing"/> (its exhaust points the other
/// way). Where it sits never matters to handling: placement adds no torque.
/// </summary>
public readonly record struct ThrusterSpec(string Size, Vector3 Position, Vector3 Facing, float Thrust, float Mass);

/// <summary>A gyro: its torque sets the turn rate. <paramref name="Weighs"/>: what one more like it would weigh, tonnes, where its own is counted with the hull's (<paramref name="Mass"/> 0).</summary>
public readonly record struct GyroSpec(string Size, Vector3 Position, float Torque, float Mass, float Weighs = 0f);

/// <summary>A hover engine: holds its ride height above ground or water, up to its lift.</summary>
public readonly record struct HoverEngineSpec(string Size, Vector3 Position, float Lift, float RideHeight, float Mass);

/// <summary>A landing leg. <see cref="Position"/> is where it hangs from the hull; the foot is Length below.</summary>
public readonly record struct GearSpec(string Size, Vector3 Position, float Length, float Mass);

/// <summary>What a block looks like. Only presentation cares; solid blocks also collide.</summary>
public enum BlockKind { Box, Prism, Glass, Glow }

/// <summary>
/// One block of the vessel's shape, in vessel-local metres (forward is -Z, up is +Y). Solid
/// blocks become the vessel's collision shape: one body per vessel, a few boxes in it.
/// </summary>
public readonly record struct HullBlock(Vector3 Center, Vector3 Size, string Color, bool Solid,
    BlockKind Kind = BlockKind.Box, Vector3 RotationDegrees = default);

/// <summary>
/// Everything handling needs to know about a vessel's build. A small interface on purpose: the
/// canonical block-and-component model can implement it later and nothing else has to change.
/// </summary>
public interface IVesselStructure
{
    string Name { get; }

    /// <summary>In Hover Mode: it rides its hover plates near the ground instead of flying on its thrusters.</summary>
    bool HoverMode { get; }
    float HullMass { get; }
    float CargoMass { get; }
    IReadOnlyList<ThrusterSpec> Thrusters { get; }
    IReadOnlyList<GyroSpec> Gyros { get; }
    IReadOnlyList<HoverEngineSpec> HoverEngines { get; }
    IReadOnlyList<GearSpec> LandingGear { get; }
    IReadOnlyList<HullBlock> Blocks { get; }

    /// <summary>Where the pilot's eyes are, vessel-local.</summary>
    Vector3 Cockpit { get; }

    /// <summary>Goes up whenever anything above changes, so cached numbers know to refresh.</summary>
    int Revision { get; }
}

/// <summary>
/// The prototype's stand-in for a real build: plain lists of components that the debug keys
/// can change (add cargo, make it lopsided).
/// </summary>
public sealed class VesselLoadout : IVesselStructure
{
    public string Name { get; init; } = "Vessel";
    public bool HoverMode { get; init; }
    public float HullMass { get; set; }
    public float CargoMass { get; private set; }
    public Vector3 Cockpit { get; init; }
    public int Revision { get; private set; }

    public List<ThrusterSpec> ThrusterList { get; } = new();
    public List<GyroSpec> GyroList { get; } = new();
    public List<HoverEngineSpec> HoverList { get; } = new();
    public List<GearSpec> GearList { get; } = new();
    public List<HullBlock> BlockList { get; } = new();

    public IReadOnlyList<ThrusterSpec> Thrusters => ThrusterList;
    public IReadOnlyList<GyroSpec> Gyros => GyroList;
    public IReadOnlyList<HoverEngineSpec> HoverEngines => HoverList;
    public IReadOnlyList<GearSpec> LandingGear => GearList;
    public IReadOnlyList<HullBlock> Blocks => BlockList;

    public void AddCargo(float tonnes)
    {
        CargoMass = Mathf.Max(0f, CargoMass + tonnes);
        Revision++;
    }

    /// <summary>
    /// Bolts every thruster onto the left flank, as badly balanced as a build can get. Handling
    /// must not change at all: thruster placement never adds torque.
    /// </summary>
    public void MakeLopsided()
    {
        float flank = BlockList.Count > 0 ? BlockList.Min(b => b.Center.X - b.Size.X / 2f) : -2f;
        for (int i = 0; i < ThrusterList.Count; i++)
        {
            ThrusterSpec t = ThrusterList[i];
            float size = t.Size == "capital" ? 3f : t.Size == "large" ? 1.2f : 0.5f;
            ThrusterList[i] = t with { Position = new Vector3(flank - size, t.Position.Y, t.Position.Z) };
        }
        Revision++;
    }

    public VesselLoadout Clone()
    {
        var copy = new VesselLoadout { Name = Name, HoverMode = HoverMode, HullMass = HullMass, Cockpit = Cockpit };
        copy.CargoMass = CargoMass;
        copy.ThrusterList.AddRange(ThrusterList);
        copy.GyroList.AddRange(GyroList);
        copy.HoverList.AddRange(HoverList);
        copy.GearList.AddRange(GearList);
        copy.BlockList.AddRange(BlockList);
        return copy;
    }
}
