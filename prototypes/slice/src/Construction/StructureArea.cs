using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Construction;

/// <summary>
/// A structure's area: its blocks' bounding box grown by one margin plus a share of its own size
/// (data/slice.json build.area), whatever the structure is. Inside it you are linked to its one
/// shared storage, and only there can you build from that storage, open the CORE tab on it, or use
/// its containers and constructors.
/// </summary>
public static class StructureArea
{
    /// <summary>How far past its blocks a structure's area reaches, m.</summary>
    public static float Margin(Vessel v, SliceRules.AreaRules rules)
    {
        var (min, max) = v.Structure.Bounds();
        float cell = v.Structure.Grid.CellSize;
        float half = MathF.Max(max.X - min.X, MathF.Max(max.Y - min.Y, max.Z - min.Z)) * cell * 0.5f + cell * 0.5f;
        return rules.Margin + rules.SizeShare * half;
    }

    /// <summary>Distance from a point in the world to the structure's blocks' bounding box (0 inside it), m.</summary>
    public static float Distance(Vessel v, Vector3 world)
    {
        var (min, max) = v.Structure.Bounds();
        float cell = v.Structure.Grid.CellSize;
        N.Vector3 lo = StructureBridge.CellCenter(v.Structure, min) - new N.Vector3(cell * 0.5f);
        N.Vector3 hi = StructureBridge.CellCenter(v.Structure, max) + new N.Vector3(cell * 0.5f);
        N.Vector3 p = v.Body.InParentToLocal(world.ToNumerics());
        N.Vector3 d = N.Vector3.Max(N.Vector3.Zero, N.Vector3.Max(lo - p, p - hi));
        return d.Length();
    }

    /// <summary>The square on the map (x and z, its zone's frame, m) that holds the whole of a structure as it is turned now.</summary>
    public static (Vector2 Min, Vector2 Max) Outline(Vessel v)
    {
        var (min, max) = v.Structure.Bounds();
        N.Vector3 half = new(v.Structure.Grid.CellSize * 0.5f);
        N.Vector3 lo = StructureBridge.CellCenter(v.Structure, min) - half, hi = StructureBridge.CellCenter(v.Structure, max) + half;
        Vector2 least = new(float.PositiveInfinity, float.PositiveInfinity), most = -least;
        for (int k = 0; k < 8; k++)
        {
            N.Vector3 p = v.Body.InParentPoint(new N.Vector3((k & 1) == 0 ? lo.X : hi.X, (k & 2) == 0 ? lo.Y : hi.Y, (k & 4) == 0 ? lo.Z : hi.Z));
            Vector2 at = new(p.X, p.Z);
            (least, most) = (least.Min(at), most.Max(at));
        }
        return (least, most);
    }

    /// <summary>Is a point inside the structure's area?</summary>
    public static bool Contains(Vessel v, Vector3 world, SliceRules.AreaRules rules) =>
        v.Structure.Count > 0 && Distance(v, world) <= Margin(v, rules);

    /// <summary>Every structure of ours (<see cref="Vessel.IsPlayers"/>: the shared storage you could link to) whose area holds a point, nearest first.</summary>
    public static List<Vessel> Around(SurfaceZone zone, Vector3 world, SliceRules.AreaRules rules) =>
        zone.Vessels.Where(v => v.IsPlayers && Contains(v, world, rules)).OrderBy(v => Distance(v, world)).ToList();

    /// <summary>
    /// The structure you are linked to: the one you are building on, aboard or seated in when it
    /// counts (a vessel parked on a base: the one you build on wins), else the nearest whose area
    /// you are in; null outside every area.
    /// </summary>
    public static Vessel Linked(SurfaceZone zone, Vector3 world, SliceRules.AreaRules rules, params Vessel[] prefer)
    {
        foreach (Vessel p in prefer)
            if (p != null && p.IsPlayers && Contains(p, world, rules)) return p;
        return Around(zone, world, rules).FirstOrDefault();
    }
}
