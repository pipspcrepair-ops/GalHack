using System;
using System.Collections.Generic;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Infra;
using Planets.Gen;
using N = System.Numerics;

namespace Slice.Surface;

/// <summary>
/// A world's land where none of it is solid (past the reach of everybody's collision, or before it is built): its ground as dug, by the faces its collision is made of, and the bridges' decks, as
/// their routes have them. What a craft's feet find there (<see cref="ILand"/>) is what they find when it turns solid.
/// </summary>
public sealed class UnsolidLand(SurfaceZone zone) : ILand
{
    /// <summary>The bridges' decks by squares of the map, each square looked up once: a world's bridges stand where they stand.</summary>
    readonly Dictionary<(int, int), List<InfraLayer.Deck>> _decks = new();
    const float Square = 32f;

    /// <summary>How far over where a line starts a deck still counts, m: a foot sunk a little into it stands on it.</summary>
    const float Sunk = 0.25f;

    public bool Solid(N.Vector3 at) => zone.Streamer.CollidesAt(at.ToGodot());

    public bool Meets(N.Vector3 from, N.Vector3 to, out N.Vector3 at)
    {
        at = from;
        N.Vector3 way = to - from;
        if (-way.Y < 0.5f * way.Length()) return false; // (lying on its side, its feet reach along the ground, not for it)
        List<InfraLayer.Deck> decks = DecksRound(from);
        if (decks.Count == 0 && Over(from.X, from.Z) && Over(to.X, to.Z) && Over(from.X, to.Z) && Over(to.X, from.Z)) return false;
        // Straight down it meets it under where it starts; a craft that leans, a few steps on: each at the height found the step before.
        for (int i = 0; i < 6; i++)
        {
            float y = Top(at.X, at.Z, from.Y, decks);
            if (y > from.Y + Sunk || y < to.Y) return false;
            N.Vector3 next = from + way * MathF.Max((y - from.Y) / way.Y, 0f);
            bool there = N.Vector2.Distance(new(next.X, next.Z), new(at.X, at.Z)) < 0.005f;
            at = next;
            if (there) break;
        }
        return true;

        bool Over(float x, float z) => zone.Planet.Terrain.Most(x, z) is { } most && to.Y > most;
    }

    float Top(float x, float z, float from, List<InfraLayer.Deck> decks)
    {
        float top = zone.Grounds.Face(x, z, from);
        foreach (InfraLayer.Deck d in decks)
            if (d.Over(x, z, zone.Planet.Width, zone.Planet.Height, out float deck, out _) && deck <= from + Sunk) top = MathF.Max(top, deck);
        return top;
    }

    List<InfraLayer.Deck> DecksRound(N.Vector3 at)
    {
        double x = Mathx.WrapX(at.X, zone.Planet.Width), z = Mathx.Wrap(at.Z, zone.Planet.Height);
        var square = ((int)Math.Floor(x / Square), (int)Math.Floor(z / Square));
        if (!_decks.TryGetValue(square, out List<InfraLayer.Deck> decks))
            _decks[square] = decks = zone.Infra?.DecksNear((square.Item1 + 0.5) * Square, (square.Item2 + 0.5) * Square, Square) ?? new();
        return decks;
    }
}
