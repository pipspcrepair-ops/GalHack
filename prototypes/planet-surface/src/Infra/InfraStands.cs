using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Planets.Gen;
using PlanetSurface.World;

namespace PlanetSurface.Infra;

/// <summary>What the roads' pieces stand on, for whoever sets something down by them (a landing): each measured on what it draws, whatever kind it is.</summary>
public partial class InfraLayer
{
    public abstract partial class Piece
    {
        Stand[] _stands;

        /// <summary>How far from its point any of it lies, m: at most <see cref="Longest"/>.</summary>
        public virtual double Far(PlanetWorld world) => 80;

        /// <summary>
        /// The ground it stands on or hangs over, asked once and kept (canonical x, z): all of what it draws and makes solid, there or taken away since (a landing's search is a
        /// worker's, and what is gone is the main thread's to know). Worker-safe.
        /// </summary>
        public IReadOnlyList<Stand> Stands(PlanetWorld world) => _stands ??= StandsOn(world).ToArray();

        /// <summary>Whether any of it can lie within a reach of a point (canonical).</summary>
        public bool May(double x, double z, double reach, PlanetWorld world)
        {
            double dx = Mathx.WrapDelta(X - x, world.Width), dz = Mathx.WrapDelta(Z - z, world.Height), far = reach + Far(world);
            return dx * dx + dz * dz < far * far;
        }

        /// <summary>Drawn once on its own, and the least box round what of it is over the ground. A piece that is ground itself, or has it from its plan, says so.</summary>
        protected virtual IEnumerable<Stand> StandsOn(PlanetWorld world)
        {
            var b = new TileBuilder(world, X, Z) { Whole = true };
            Emit(b);
            return Stand.Round(b) is { } box ? new[] { box } : Array.Empty<Stand>();
        }
    }

    /// <summary>A box on the map something stands in: its middle (world x, z, any copy), the way it lies (a unit vector), and its half-sizes along that and across it, m.</summary>
    public readonly record struct Stand(double X, double Z, double DirX, double DirZ, double Along, double Across)
    {
        public static Stand Round(double x, double z, double r) => new(x, z, 1, 0, r, r);

        /// <summary>The least box, whichever way it lies, round all a tile holds that is over the ground; null if none of it is.</summary>
        public static Stand? Round(TileBuilder b)
        {
            var ground = new Dictionary<(int, int), float>();
            float Corner(int x, int z) => ground.TryGetValue((x, z), out float g) ? g : ground[(x, z)] = b.Ground(b.OriginX + x * 0.5, b.OriginZ + z * 0.5);
            var over = new List<(double X, double Z)>();
            foreach (Vector3 p in b.Points())
            {
                // (Over the lowest ground of its half metre: a wall's face stands where the ground steps down.)
                (int x, int z) = ((int)MathF.Floor(p.X * 2f), (int)MathF.Floor(p.Z * 2f));
                if (p.Y > MathF.Min(MathF.Min(Corner(x, z), Corner(x + 1, z)), MathF.Min(Corner(x, z + 1), Corner(x + 1, z + 1))) - 0.1f) over.Add((p.X, p.Z));
            }
            List<(double X, double Z)> hull = Hull(over);
            if (hull.Count == 0) return null;
            Stand best = default;
            double least = double.PositiveInfinity;
            for (int i = 0; i < hull.Count; i++)
            {
                // (Its least box lies along one side of its outline.)
                var (a, c) = (hull[i], hull[(i + 1) % hull.Count]);
                double dx = c.X - a.X, dz = c.Z - a.Z, len = Math.Sqrt(dx * dx + dz * dz);
                (dx, dz) = len < 1e-6 ? (1, 0) : (dx / len, dz / len);
                double u0 = hull.Min(p => p.X * dx + p.Z * dz), u1 = hull.Max(p => p.X * dx + p.Z * dz), v0 = hull.Min(p => p.Z * dx - p.X * dz), v1 = hull.Max(p => p.Z * dx - p.X * dz);
                if ((u1 - u0 + 0.1) * (v1 - v0 + 0.1) >= least) continue;
                least = (u1 - u0 + 0.1) * (v1 - v0 + 0.1);
                double u = (u0 + u1) / 2, v = (v0 + v1) / 2;
                best = new(Mathx.WrapX(b.OriginX + u * dx - v * dz, b.World.Width), Mathx.Wrap(b.OriginZ + u * dz + v * dx, b.World.Height), dx, dz, (u1 - u0) / 2, (v1 - v0) / 2);
            }
            return best;
        }

        /// <summary>The outline round some points (Andrew's chains).</summary>
        static List<(double X, double Z)> Hull(List<(double X, double Z)> points)
        {
            var sorted = points.Distinct().OrderBy(p => p.X).ThenBy(p => p.Z).ToList();
            if (sorted.Count < 3) return sorted;
            var hull = new List<(double X, double Z)>();
            foreach (var chain in new[] { sorted, Enumerable.Reverse(sorted).ToList() })
            {
                int from = hull.Count;
                foreach (var p in chain)
                {
                    while (hull.Count >= from + 2 && (hull[^1].X - hull[^2].X) * (p.Z - hull[^2].Z) - (hull[^1].Z - hull[^2].Z) * (p.X - hull[^2].X) <= 0) hull.RemoveAt(hull.Count - 1);
                    hull.Add(p);
                }
                hull.RemoveAt(hull.Count - 1);
            }
            return hull;
        }

        /// <summary>From one point to another (the same copy), this far either side of the line and past its ends.</summary>
        public static Stand Between(double ax, double az, double bx, double bz, double across, double past = 0)
        {
            double dx = bx - ax, dz = bz - az, len = Math.Sqrt(dx * dx + dz * dz);
            return len < 1e-6 ? Round(ax, az, Math.Max(across, past)) : new((ax + bx) / 2, (az + bz) / 2, dx / len, dz / len, len / 2 + past, across);
        }

        /// <summary>How far a point is from it on the map, the short way round the seams, m (0: in it).</summary>
        public double Gap(double x, double z, double width, double height)
        {
            double dx = Mathx.WrapDelta(x - X, width), dz = Mathx.WrapDelta(z - Z, height);
            double u = Math.Max(0, Math.Abs(dx * DirX + dz * DirZ) - Along), v = Math.Max(0, Math.Abs(dz * DirX - dx * DirZ) - Across);
            return Math.Sqrt(u * u + v * v);
        }
    }

    /// <summary>A standing stretch of a bridge's deck, as its route has it: the box it covers, its top at that box's near and far end, and how thick it is.</summary>
    public readonly record struct Deck(Stand On, float From, float To, float Thick)
    {
        /// <summary>Whether a column goes through it: its top there, and how far in from the nearer side of it, m.</summary>
        public bool Over(double x, double z, double width, double height, out float top, out float inside)
        {
            double dx = Mathx.WrapDelta(x - On.X, width), dz = Mathx.WrapDelta(z - On.Z, height), u = dx * On.DirX + dz * On.DirZ;
            top = From + (To - From) * (float)Math.Clamp(0.5 + u / (2 * On.Along), 0, 1);
            inside = (float)(On.Across - Math.Abs(dz * On.DirX - dx * On.DirZ));
            return inside >= 0f && Math.Abs(u) <= On.Along;
        }

        /// <summary>Its top at the end of it, or the point along it, nearest a column.</summary>
        public float NearestTop(double x, double z, double width, double height)
        {
            Over(x, z, width, height, out float top, out _);
            return top;
        }
    }

    /// <summary>A bridge's rail and kerb over its deck: how high it stands, and how far in from the deck's side, m.</summary>
    public const float RailTop = 1.1f, RailIn = 0.35f;

    /// <summary>The furthest any piece reaches from its point, m: a wire to its far pylon (PowerLines' longest span).</summary>
    public const double Longest = 480;

    /// <summary>
    /// The planned pieces that may reach within some way of a point (canonical x, z), and the bridges' decks there, whether or not their tiles stand. The plan is waited for
    /// if it isn't done. Worker-safe.
    /// </summary>
    public (List<Piece> Pieces, List<Deck> Decks) Near(double x, double z, double reach) =>
        (Within(x, z, reach + Longest).Where(p => p.May(x, z, reach, _world)).ToList(), DecksNear(x, z, reach));

    /// <summary>The standing stretches of the bridges' decks within a reach of a point (canonical x, z), as <see cref="Near"/> has them: a few tiles' look. Worker-safe.</summary>
    public List<Deck> DecksNear(double x, double z, double reach)
    {
        var decks = new List<Deck>();
        if (_world == null) return decks;
        foreach (Piece p in Within(x, z, reach + DeckReach))
            if (p is BridgeStretch { Deck: { } deck } && deck.On.Gap(x, z, _world.Width, _world.Height) < reach) decks.Add(deck);
        return decks;
    }

    /// <summary>The furthest any of a bridge's stretch lies from its point, m: its length and half the widest deck's width.</summary>
    const double DeckReach = 14;

    /// <summary>The pieces of every tile that a square round a point reaches into, each once.</summary>
    IEnumerable<Piece> Within(double x, double z, double far)
    {
        Dictionary<long, List<Piece>> pieces = Pieces;
        var seen = new HashSet<long>();
        for (int j = (int)Math.Floor((z - far) / TileSize); j <= (int)Math.Floor((z + far) / TileSize); j++)
        for (int i = (int)Math.Floor((x - far) / TileSize); i <= (int)Math.Floor((x + far) / TileSize); i++)
        {
            var (ii, jj) = _grid.Canonical(i, j);
            if (!seen.Add(Key(ii, jj)) || !pieces.TryGetValue(Key(ii, jj), out var list)) continue;
            foreach (Piece p in list) yield return p;
        }
    }
}
