using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PlanetSurface.Infra;
using Planets.Gen;
using Slice.Surface;

namespace Slice.Vessels;

/// <summary>
/// What a craft stands on at a place: the ground there, or a bridge's deck where it stands or comes down on one. The one reading of it, for a craft that is parked, set down whole
/// or built (<see cref="Vessel.Settle"/>, PLACE, the projector: <see cref="Here"/>) and for a ship looking for a spot to land (<see cref="Places.LandingGround"/>, on the ground as
/// it was before any digging, wherever it is). <see cref="Standing"/> says how it stands on it.
/// </summary>
/// <param name="Foot">What a foot stands on at a column; negative infinity: nothing there bears one.</param>
/// <param name="Quick">The same for a first look, without what costs more to find.</param>
/// <param name="Top">What a hull meets coming straight down there.</param>
/// <param name="Solid">Whether a point is in it, where that is quicker to ask than its top; null: not told.</param>
/// <param name="ByDeck">A bridge's deck is in its reach: a foot off it hangs over whatever the bridge crosses.</param>
/// <param name="Roof">Under a bridge, the underside of its deck over a column, which a craft there stands clear of; null: open sky.</param>
public readonly record struct Underfoot(Func<float, float, float> Foot, Func<float, float, float> Quick, Func<float, float, float> Top, Func<Vector3, float, bool> Solid, bool ByDeck,
    Func<float, float, float> Roof = null)
{
    /// <summary>
    /// As it is now, round a column, for a craft at a height or somebody setting one down from one: the ground as dug, and the bridges whose decks lie at or under that height
    /// there (from under a bridge, the ground under it, with the deck for its roof).
    /// </summary>
    /// <param name="reach">How far round the column it is asked, m.</param>
    /// <param name="pad">Half a foot's width, m: all of it stands on a deck, or none.</param>
    public static Underfoot Here(SurfaceZone zone, Vector3 from, float x, float z, float reach, float pad) => Here(zone, Ground(zone), from, x, z, reach, pad);

    /// <summary>The same for a craft that is there already: the ground too at or under its height, not the top of the rock it lies under.</summary>
    public static Underfoot Under(SurfaceZone zone, Vector3 from, float x, float z, float reach, float pad)
    {
        Grounds grounds = zone.Grounds;
        Func<float, float, float> face = (x, z) => grounds.Face(x, z, from.Y);
        return Here(zone, new(face, face, face, null, false), from, x, z, reach, pad);
    }

    static Underfoot Here(SurfaceZone zone, Underfoot ground, Vector3 from, float x, float z, float reach, float pad)
    {
        List<InfraLayer.Deck> decks = DecksHere(zone, from, x, z, reach, out List<InfraLayer.Deck> over);
        Func<float, float, float> roof = null;
        if (over is { Count: > 0 })
            roof = (x, z) =>
            {
                float low = float.PositiveInfinity;
                foreach (InfraLayer.Deck d in over)
                    if (d.Over(x, z, zone.Planet.Width, zone.Planet.Height, out float y, out _)) low = MathF.Min(low, y - d.Thick);
                return low;
            };
        return (decks is { Count: > 0 } ? OnDecks(decks, zone.Planet.Width, zone.Planet.Height, ground.Foot, ground.Top, pad) : ground) with { Roof = roof };
    }

    /// <summary>The ground as it is now, whatever crosses over it: its faces, which are what a foot stands on and a hull meets.</summary>
    public static Underfoot Ground(SurfaceZone zone)
    {
        Grounds grounds = zone.Grounds;
        return new(grounds.Face, grounds.Face, grounds.Face, (p, inside) => grounds.Solid(p + Vector3.Down * OffFace, inside), false);
    }

    /// <summary>A point this far over the ground by its density, m, may be in the ground as it is drawn: its face is asked.</summary>
    const float OffFace = 0.5f;

    /// <summary>Whether somebody at a point stands on a bridge.</summary>
    public static bool OnBridge(SurfaceZone zone, Vector3 feet) =>
        DecksHere(zone, feet, feet.X, feet.Z, 0.5f, out _) is { Count: > 0 } decks && decks.Any(d => MathF.Abs(d.NearestTop(feet.X, feet.Z, zone.Planet.Width, zone.Planet.Height) - feet.Y) < OnIt);

    /// <summary>The middle of a bridge near a point ahead of somebody who stands on one, and the way it runs there; null with none that near.</summary>
    public static (Vector3 At, Vector3 Along)? Middle(SurfaceZone zone, Vector3 from, Vector3 at, float within)
    {
        if (DecksHere(zone, from, at.X, at.Z, within, out _) is not { Count: > 0 } decks) return null;
        double w = zone.Planet.Width, h = zone.Planet.Height, cx = Mathx.WrapX(at.X, w), cz = Mathx.Wrap(at.Z, h);
        InfraLayer.Stand on = decks.MinBy(d => d.On.Gap(cx, cz, w, h)).On;
        var off = new Vector3((float)Mathx.WrapDelta(on.X - cx, w), 0f, (float)Mathx.WrapDelta(on.Z - cz, h));
        var along = new Vector3((float)on.DirX, 0f, (float)on.DirZ);
        return (at + off + along * Math.Clamp(-along.Dot(off), (float)-on.Along, (float)on.Along), along);
    }

    /// <summary>How far off a deck's top somebody still stands on it, m; and how much a deck may rise from a height, a metre along, and still be the one at that height.</summary>
    const float OnIt = 1f, Rises = 0.12f;

    /// <summary>The decks round a column at or under a height, and those over it; null with no bridges here.</summary>
    static List<InfraLayer.Deck> DecksHere(SurfaceZone zone, Vector3 from, float x, float z, float reach, out List<InfraLayer.Deck> over)
    {
        over = null;
        if (!zone.HasGround || zone.Infra == null) return null;
        double w = zone.Planet.Width, h = zone.Planet.Height, cx = Mathx.WrapX(x, w), cz = Mathx.Wrap(z, h);
        List<InfraLayer.Deck> decks = zone.Infra.DecksNear(cx, cz, reach);
        bool Above(InfraLayer.Deck d) => d.NearestTop(cx, cz, w, h) > from.Y + OnIt * 0.5f + Rises * (float)(d.On.Gap(Mathx.WrapX(from.X, w), Mathx.Wrap(from.Z, h), w, h) + d.On.Along * 2);
        over = decks.FindAll(Above);
        decks.RemoveAll(Above);
        return decks;
    }

    /// <summary>Some decks over a ground: a foot stands on a deck clear of its rails, or on the ground past it; a hull meets the rails too.</summary>
    /// <param name="ground">What a foot stands on past the decks.</param>
    /// <param name="top">What a hull meets there.</param>
    public static Underfoot OnDecks(List<InfraLayer.Deck> decks, double width, double height, Func<float, float, float> ground, Func<float, float, float> top, float pad)
    {
        Func<float, float, float> foot = (x, z) => Deck(x, z, pad, 0f, float.NegativeInfinity) ?? ground(x, z);
        return new(foot, foot, (x, z) => Deck(x, z, 0.15f, InfraLayer.RailTop, null) ?? top(x, z), null, true);

        // The highest deck over a column, or null; within a margin of its rails, their height over it, or what is given for there.
        float? Deck(float x, float z, float margin, float rail, float? onRail)
        {
            float? at = null;
            foreach (InfraLayer.Deck d in decks)
                if (d.Over(x, z, width, height, out float y, out float inside))
                {
                    if (inside < InfraLayer.RailIn + margin) y = onRail ?? y + rail;
                    if (!(at > y)) at = y;
                }
            return at;
        }
    }
}
