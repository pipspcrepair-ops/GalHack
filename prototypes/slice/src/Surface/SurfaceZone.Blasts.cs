using GalHack.Items.Bridge;
using System.Collections.Generic;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Places;
using Slice.Vessels;
using TerrainDigging.Terrain;
using Weather.Model;
using N = System.Numerics;

namespace Slice.Surface;

public partial class SurfaceZone
{
    readonly List<Vessel> _inBlast = new();
    readonly List<Place> _placesInBlast = new();

    /// <summary>
    /// A blast that goes off in this world, as everything in its way leaves it (T4.1; <see cref="BlastField"/>): blocks of any structure or
    /// place, shut doors, force fields and the ground each keep from what is behind them what they take themselves, and a shield bubble
    /// it went off outside of keeps all of it from what is inside (<see cref="Shields.Blast"/>). Whatever a blast may harm asks this one
    /// field what reaches it. Worked out before any of its harm is done.
    /// </summary>
    /// <param name="amount">At its middle, in hit points of a block.</param>
    /// <param name="from">Where it came from, if not from its own middle (lightning: the sky).</param>
    /// <param name="burst">The bubble, as it stood, that the round going off burst as it struck.</param>
    public BlastField Blast(N.Vector3 at, float radius, float amount, DamageType type = DamageType.Explosive, N.Vector3? from = null, Ovaloid? burst = null)
    {
        BlastCover cover = Shields.Blast(at, radius, amount, from, burst);
        _inBlast.Clear();
        _placesInBlast.Clear();
        foreach (Vessel v in Vessels)
        {
            if (!GodotObject.IsInstanceValid(v.Node) || v.Structure.Count == 0) continue;
            var (lo, hi) = v.Structure.Bounds();
            float cell = v.Structure.Grid.CellSize;
            N.Vector3 local = v.Body.InParentToLocal(at), near = N.Vector3.Clamp(local, (lo.ToVector3() - new N.Vector3(0.5f)) * cell, (hi.ToVector3() + new N.Vector3(0.5f)) * cell);
            if (N.Vector3.DistanceSquared(local, near) < (radius + 1f) * (radius + 1f)) _inBlast.Add(v);
        }
        foreach (Place p in Places.Standing)
            if (p.Ready && p.Within(at.ToGodot(), radius + 1f)) _placesInBlast.Add(p);
        return BlastField.Fill(at, radius, amount, p => Stands(p, type), cover.None ? null : cover.Share);
    }

    /// <summary>What stands at a point takes off a blast going through it, in hit points of a block.</summary>
    float Stands(N.Vector3 p, DamageType type)
    {
        foreach (Vessel v in _inBlast)
        {
            GalHack.Structures.Int3 cell = StructureBridge.CellAt(v.Structure, v.Body.InParentToLocal(p));
            if (Damage.Stands(v.Structure, cell, type) is > 0f and var block) return block;
            if (ForceFields.StandsIn(v.Structure, cell) is > 0f and var field) return field;
        }
        Vector3 at = p.ToGodot();
        foreach (Place place in _placesInBlast)
            if (place.Stands(at) is > 0f and var built) return built;
        if (!Grounds.Solid(at)) return 0f;
        return Grounds.Material(at) switch
        {
            CellMaterial.Bedrock => float.PositiveInfinity,
            CellMaterial.Soil or CellMaterial.Air => Data.Rules.Blast.Soil, // (the ground's skin lies partly in cells that are air)
            _ => Data.Rules.Blast.Rock,
        };
    }

    (long Tick, N.Vector3 At) _bolt = (-1, default);
    BlastField _boltField;

    /// <summary>How far up lightning comes from, m: over any bubble.</summary>
    const float BoltFrom = 1000f;

    /// <summary>Lightning that struck, as a small blast just over what it struck: one for everything near that hears of the one strike, so bubbles take it once.</summary>
    public BlastField Lightning(WeatherEvent e)
    {
        var at = new N.Vector3(e.Position.X, e.Position.Y + 0.1f, e.Position.Z);
        if (_bolt == (Tick, at)) return _boltField;
        _bolt = (Tick, at);
        return _boltField = Blast(at, e.DamageRadius, e.Damage * VesselDamage.LightningToBlocks, DamageType.Energy, from: at + N.Vector3.UnitY * BoltFrom);
    }
}
