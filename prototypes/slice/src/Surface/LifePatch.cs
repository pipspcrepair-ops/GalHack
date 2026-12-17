using System;
using System.Collections.Generic;
using Godot;
using Wildlife;

namespace Slice.Surface;

/// <summary>
/// One square of a world's ground with the creatures and people living on it: a wildlife sim in its own frame, its middle at
/// <see cref="Origin"/> (zone frame). A world has one round each group of its points (<see cref="WildlifePatch.Patches"/>);
/// no two overlap, so every creature lives in exactly one.
/// </summary>
public sealed class LifePatch
{
    public WildSim Sim { get; internal set; }

    /// <summary>Its middle, in the zone's frame.</summary>
    public Vector3 Origin { get; internal set; }

    /// <summary>How far its ground reaches from its middle on each axis, m.</summary>
    public float Half => Sim.Terrain.HalfSize;

    /// <summary>The one-point half it was laid out for (<see cref="WildlifePatch.PatchHalf"/> then): a new spawn distance lays it out again.</summary>
    internal float MadeFor;

    /// <summary>Its woods' footprints with their plants' scatter ids, and whether it was baked with them.</summary>
    internal List<(long Id, Obstacle O)> Trunks = new();
    internal bool Wooded;

    /// <summary>The sleepers it keeps life round this tick (the world's points it holds), in the game's order.</summary>
    internal readonly List<WildlifePatch.Keeping> Round = new();

    public Vector3 PatchLocal(Vector3 zone) => zone - Origin;
    public Vector3 FromPatch(Vector3 local) => local + Origin;

    /// <summary>Whether a zone point (at the copy nearest the middle) is on its ground, <paramref name="margin"/> in from its edge.</summary>
    public bool Holds(Vector3 zone, float margin = 0f) => MathF.Abs(zone.X - Origin.X) <= Half - margin && MathF.Abs(zone.Z - Origin.Z) <= Half - margin;

    /// <summary>How far a zone point (at the copy nearest the middle) is outside its square, m (0 on it): the larger of the two axes'.</summary>
    public float Outside(Vector3 zone) => MathF.Max(0f, MathF.Max(MathF.Abs(zone.X - Origin.X), MathF.Abs(zone.Z - Origin.Z)) - Half);
}
