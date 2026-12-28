using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Terrain;
using Planets.Gen;
using PlanetSurface.Infra;
using PlanetSurface.World;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Places;

/// <summary>
/// The ground a ship that flies itself may put down on round a point (the owner, 24 Dec: a road, a bridge's deck and ground with rooms or tunnels under it are ground like
/// any other; what stands on it is in the way). All of it from the world's plan: its undug ground, its bridges' decks as their routes have them, and what the roads and
/// the ground carry, each by its own size. So it is the same in every player's game, whatever has streamed in. Worker-safe.
/// </summary>
public sealed class LandingGround
{
    readonly PlanetWorld _planet;
    readonly List<InfraLayer.Piece> _pieces;
    readonly List<InfraLayer.Deck> _decks;
    readonly List<(N.Vector3 At, float Keep)> _hulls;
    readonly HashSet<TerrainStamp> _craters;
    readonly float _pad;
    readonly Yard _yard;

    /// <param name="hulls">The other hulls there, and how far off each one's middle another keeps.</param>
    /// <param name="round">The point (frame) and how far round it anything is asked.</param>
    /// <param name="pad">Half a foot's width, m: all of it stands on a deck, or none.</param>
    /// <param name="yard">The place whose open ground it may put down on; every other's is refused, and so are all with none.</param>
    public LandingGround(PlanetWorld planet, InfraLayer infra, List<(N.Vector3 At, float Keep)> hulls, N.Vector3 round, float reach, float pad, Yard yard = null)
    {
        (_planet, _hulls, _pad, _yard) = (planet, hulls, pad, yard);
        (_pieces, _decks) = infra.Near(X(round.X), Z(round.Z), reach);
        _craters = new(planet.Infra.Craters);
    }

    /// <summary>Whether the ground within a reach of a point (frame) carries something of the world's own: a place with its apron, a road and its shoulders, a bridge, what stands by a road, a way down.</summary>
    public bool Carries(N.Vector3 p, float r)
    {
        double cx = X(p.X), cz = Z(p.Z);
        for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
                if (_planet.Source.Built(X(p.X + i * r), Z(p.Z + j * r), out bool road) >= 1f || road) return true;
        return DeckAt(p) != null || _planet.Undergrounds.Any(u => u.Opens(cx, cz, r, _planet.Width, _planet.Height))
            || _pieces.Any(q => q.May(cx, cz, r, _planet) && q.Stands(_planet).Any(s => s.Gap(cx, cz, _planet.Width, _planet.Height) < r));
    }

    double X(double x) => Mathx.WrapX(x, _planet.Width);
    double Z(double z) => Mathx.Wrap(z, _planet.Height);

    /// <summary>
    /// Whether a hull this wide can't put down at a spot (frame) whatever the ground's shape there: water, a place's or a ruin's ground (but the open part of its <see cref="Yard"/>), a way down under it (it would shut
    /// it in), or in its reach another hull or anything that stands by a road or on it, a pole, a wire, a wreck.
    /// </summary>
    public bool Taken(N.Vector3 p, float r)
    {
        double cx = X(p.X), cz = Z(p.Z);
        if (_yard != null && (!_yard.Open(cx, cz) || Holed(p, r))) return true;
        // Off every place's and ruin's ground by its reach and a margin, room to its doors, looked up in the ground's own buckets.
        float m = r + 4f;
        foreach (var (ox, oz) in new[] { (0f, 0f), (-m, -m), (m, -m), (-m, m), (m, m) })
            foreach (int i in _planet.Source.StampsAt(cx + ox, cz + oz))
            {
                TerrainStamp st = _planet.Source.Stamps[i];
                if (st.Shape == StampShape.Road || st.Shape == StampShape.Buried && st.Clear <= 0f || _craters.Contains(st) || _yard?.Has(st) == true) continue;
                double dx = Mathx.WrapDelta(cx - st.MinX, _planet.Width), dz = Mathx.WrapDelta(cz - st.MinZ, _planet.Height);
                if (dx > -m && dx < st.MaxX - st.MinX + m && dz > -m && dz < st.MaxZ - st.MinZ + m) return true;
            }
        foreach (UnderTown under in _planet.Undergrounds)
            if (under.Opens(cx, cz, r, _planet.Width, _planet.Height)) return true;
        if (HullNear(_planet, _hulls, p, r)) return true;
        // Dry in its middle and all round its reach; over a deck, whatever that crosses (what its feet stand on is asked of each).
        if (DeckAt(p) == null)
        {
            if (_planet.Map.IsSea(cx, cz) || Wet(p.X, p.Z, 1f)) return true;
            for (int k = 0; k < 8; k++)
                if (Wet(p.X + MathF.Cos(k * MathF.Tau / 8f) * r, p.Z + MathF.Sin(k * MathF.Tau / 8f) * r, 0.1f)) return true;
        }
        // (The last, as a piece is measured the first time it is asked. Its reach is over a metre past its corners: a way out of any door.)
        foreach (InfraLayer.Piece piece in _pieces)
            if (piece.May(cx, cz, r, _planet))
                foreach (InfraLayer.Stand s in piece.Stands(_planet))
                    if (s.Gap(cx, cz, _planet.Width, _planet.Height) < r) return true;
        return false;
    }

    /// <summary>Whether the ground opens anywhere in a hull's reach (a place's cellar steps, a shaft): it would shut that in.</summary>
    bool Holed(N.Vector3 p, float r)
    {
        for (float x = -r; x <= r; x++)
            for (float z = -r; z <= r; z++)
                if (x * x + z * z <= r * r && _planet.Terrain.Hole(p.X + x, p.Z + z)) return true;
        return false;
    }

    /// <summary>Whether a hull is within reach of a point, the short way round the world: a ship and what stands there may be in two copies of it.</summary>
    public static bool HullNear(PlanetWorld planet, List<(N.Vector3 At, float Keep)> hulls, N.Vector3 p, float r) =>
        hulls.Any(h => MathX.Flat(planet.NearestCopy(h.At.ToGodot(), p.ToGodot()).ToNumerics() - p).Length() < r + h.Keep);

    bool Wet(float x, float z, float over)
    {
        float h = _planet.Terrain.Natural(x, z);
        return !float.IsFinite(h) || h < _planet.Source.WaterLevel + over || _planet.Source.WaterSurfaceAt(X(x), Z(z), out _);
    }

    /// <summary>The height of the bridge's deck at a point (frame), or null off every one.</summary>
    public float? DeckAt(N.Vector3 p)
    {
        float? top = null;
        foreach (InfraLayer.Deck d in _decks)
            if (d.Over(p.X, p.Z, _planet.Width, _planet.Height, out float y, out _) && !(top > y)) top = y;
        return top;
    }

    /// <summary>Points along the middles of the bridges' decks, 12 m apart, between two distances from a point (frame), each with the way along the deck that leads away from it.</summary>
    public IEnumerable<(N.Vector3 At, N.Vector3 Along)> OnDecks(N.Vector3 from, float least, float most)
    {
        for (int i = 1; i < _decks.Count; i += 3)
        {
            InfraLayer.Stand on = _decks[i].On;
            var off = new N.Vector3((float)Mathx.WrapDelta(on.X - from.X, _planet.Width), 0f, (float)Mathx.WrapDelta(on.Z - from.Z, _planet.Height));
            if (off.Length() is var d && (d < least || d >= most)) continue;
            var along = new N.Vector3((float)on.DirX, 0f, (float)on.DirZ);
            yield return (from + off, N.Vector3.Dot(along, off) < 0f ? -along : along);
        }
    }

    /// <summary>
    /// What a hull stands on at a spot (<see cref="Underfoot"/>): the ground, no foot on a shaft or a stairwell's mouth; by a bridge its deck, the ground past it only where it is dry.
    /// </summary>
    public Underfoot FloorAt(N.Vector3 p, float r)
    {
        var decks = _decks.Where(d => d.On.Gap(p.X, p.Z, _planet.Width, _planet.Height) < r).ToList();
        Ground ground = _planet.Terrain;
        Func<float, float, float> natural = (x, z) => ground.Natural(x, z);
        return decks.Count == 0 ? new((x, z) => ground.Hole(x, z) ? float.NegativeInfinity : ground.Natural(x, z), natural, natural, null, false)
            : Underfoot.OnDecks(decks, _planet.Width, _planet.Height, (x, z) => Wet(x, z, 0f) || ground.Hole(x, z) ? float.NegativeInfinity : ground.Natural(x, z), natural, _pad);
    }
}
