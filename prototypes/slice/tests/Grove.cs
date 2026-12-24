using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PlanetSurface.Terrain;
using Planets.Look;
using Slice.Game;
using static GalHack.Testing.Checks;
using Plant = GalHack.Plants.Plant;
using PlantFamily = GalHack.Plants.PlantFamily;

namespace Slice.Tests;

/// <summary>
/// Trees of this world's own stood where a test wants them, at sizes its kinds grow to here, the way the world stands a ruin's trees: in the
/// ground palette's planted set, which the streamer builds, trunk and crown colliders and all, as it brings that ground in. So they stand on
/// ground it has not brought in yet, 1.2 km from the start or more, inside the frame.
/// </summary>
public static class Grove
{
    /// <summary>A species at a size: how much it weighs by the test's own sum (living wood at a tonne a cubic metre, a tree 0.65 of the cylinder round it), t.</summary>
    public readonly record struct Kind(Flora Look, Plant Species, float Scale)
    {
        public float Radius => Species.TrunkRadius * Scale;
        public float Height => Species.Height * Scale;
        public float Tonnes => 0.65f * MathF.PI * Radius * Radius * Height;
        public override string ToString() => $"{Tonnes:F2} t {Species.Family} ({Radius * 2f:F2} m thick, {Height:F0} m tall)";
    }

    public readonly record struct Stood(long Id, Vector3 Root, Kind Of);

    /// <summary>Every tree species of this world that falls as a tree does, at the least, the middle and the most of the sizes it grows to, lightest first. None on a world without trees.</summary>
    public static List<Kind> Kinds(Game.Game game, Func<Plant, bool> wanted = null)
    {
        PlanetFlora book = game.Zone.Planet.Palette.Flora;
        var kinds = new List<Kind>();
        foreach (Plant plant in book.Book.Plants)
        {
            if (!plant.Tree || !plant.Solid || plant.Near == null || book.ScaleRange(plant.Family) is not var (lo, hi) || wanted != null && !wanted(plant)) continue;
            Flora? look = plant.Family is PlantFamily.Swamp or PlantFamily.Drowned ? Flora.Broadleaf
                : Enum.GetValues<Flora>().Where(k => Slice.Player.TreeFx.IsTree(k) && PlanetFlora.FamilyOf(k) == plant.Family).Select(k => (Flora?)k).FirstOrDefault();
            if (look is not { } l) continue; // (a cactus is worn away, not felled)
            foreach (float size in new[] { lo, (lo + hi) * 0.5f, hi }) kinds.Add(new Kind(l, plant, size));
        }
        return kinds.OrderBy(k => k.Tonnes).ToList();
    }

    /// <summary>How much an even strip may step in 6 m, m.</summary>
    const float Even = 1.2f;

    static readonly List<Vector3> Used = new();
    static Game.Game _usedIn;

    /// <summary>
    /// Dry ground 1.2 to 2.6 km from the start, away from places, roads and what stands beside them, the most even of those looked at over a strip <paramref name="length"/> m
    /// ahead of it and <paramref name="half"/> each side: its near end's middle, and the way it runs. Where none there is even enough to fly low
    /// over (a craft level over ground that drops away clears a low tree), or it is all water, it looks on, farther and farther out. Each call
    /// gives another, 300 m or more from every one before it (ground already brought in takes no more trees).
    /// </summary>
    public static (Vector3 From, Vector3 Way) Strip(Game.Game game, float length, float half, int which = 0)
    {
        var zone = game.Zone;
        var planet = zone.Planet;
        if (_usedIn != game) Used.Clear();
        _usedIn = game;
        (Vector3 From, Vector3 Way, float Worst) best = (default, Vector3.Forward, float.MaxValue);
        for (int i = 0; i < 240 || best.Worst > Even && i < 1400 || best.Worst >= 1000f && i < 6000; i++) // (a coast with little land near, most of it used: on over the whole world)
        {
            float a = (i + which * 37) * 2.399f, r = 1200f + (i * 53 + which * 211) % (1400 + 4 * Math.Max(0, i - 240));
            Vector3 at = game.Start + new Vector3(MathF.Cos(a) * r, 0f, MathF.Sin(a) * r), c = planet.Canonical(at);
            if (at.X < 300f || at.X > planet.Width - 300f || at.Z < 300f || at.Z > planet.Height - 300f || Used.Any(u => new Vector2(u.X - at.X, u.Z - at.Z).Length() < 300f)) continue;
            for (int k = 0; k < 4; k++)
            {
                Vector3 way = Vector3.Forward.Rotated(Vector3.Up, k * MathF.Tau / 8f + a), side = way.Cross(Vector3.Up);
                float worst = 0f, last = float.NaN;
                for (float d = -20f; d <= length + 10f && worst < best.Worst; d += 6f)
                {
                    // (a ruin, a wreck site or a pole beside a road isn't there till somebody is near: the world's plan says where they'll stand)
                    Vector3 on = planet.Canonical(at + way * d);
                    if (Playthrough.WorksPlanned(zone, on, half)) worst = 1000f;
                    float middle = zone.Grounds.Natural(at.X + way.X * d, at.Z + way.Z * d);
                    if (!float.IsNaN(last)) worst = MathF.Max(worst, MathF.Abs(middle - last));
                    last = middle;
                    for (float s = -half; s <= half; s += MathF.Max(4f, half / 3f))
                    {
                        Vector3 p = at + way * d + side * s;
                        float h = zone.Grounds.Natural(p.X, p.Z);
                        bool built = planet.Source.Built(planet.Canonical(p).X, planet.Canonical(p).Z, out bool road) > 0f || road;
                        worst = MathF.Max(worst, built || h < planet.Source.WaterLevel + 1.5f || planet.WaterSurfaceAt(p) != null ? 1000f : MathF.Abs(h - middle) * 6f / MathF.Max(6f, MathF.Abs(s)));
                    }
                }
                if (worst < best.Worst) best = (zone.Grounds.NaturalAt(at.X, at.Z), way, worst);
            }
        }
        GD.Print($"  (set-up: a strip {length:F0} by {half * 2f:F0} m at {best.From}, its ground stepping {best.Worst:F1} m at most in 6)");
        if (best.Worst >= 1000f) Fail($"SET-UP MISS: no dry ground {length:F0} by {half * 2f:F0} m clear of places, roads and what stands beside them in 6000 looks out from the start");
        Used.Add(best.From);
        return (best.From, best.Way);
    }

    /// <summary>
    /// A wood planted along a strip, from <paramref name="first"/> m on for <paramref name="deep"/> m and <paramref name="half"/> m each side: a tree about
    /// every <paramref name="apart"/> m, any of these kinds and sizes alike, set by the run's seed (so it is the same wood for whoever comes into it).
    /// </summary>
    public static List<Stood> Wood(Game.Game game, Vector3 from, Vector3 way, float first, float deep, float half, float apart, IReadOnlyList<Kind> kinds)
    {
        Vector3 side = way.Cross(Vector3.Up);
        var rng = new Random((int)(WorldChoice.Tested.Seed % int.MaxValue));
        var spots = new List<(Vector3, Kind)>();
        for (float d = 0f; d < deep; d += apart)
            for (float s = -half; s <= half; s += apart)
                spots.Add((from + way * (first + d + (rng.NextSingle() - 0.5f) * apart * 0.4f) + side * (s + (rng.NextSingle() - 0.5f) * apart * 0.4f), kinds[rng.Next(kinds.Count)]));
        return Plant(game, spots);
    }

    /// <summary>Trees planted at points (frame), to stand once that ground is brought in.</summary>
    public static List<Stood> Plant(Game.Game game, IEnumerable<(Vector3 At, Kind Of)> trees)
    {
        var planet = game.Zone.Planet;
        var stood = new List<Stood>();
        foreach (var (at, of) in trees)
        {
            Vector3 c = planet.Canonical(at);
            float foot = planet.Source.SurfaceHeight(c.X, c.Z);
            long id = FarBuilder.ScatterIdAt(c.X, c.Z);
            planet.Palette.Planted[id] = new PlantedFlora(of.Look, c.X, c.Z, foot, of.Scale, stood.Count * 1.7f, planet.Palette.Flora.Tint(of.Species, 0.5f, c.X, c.Z), of.Species);
            stood.Add(new Stood(id, at with { Y = foot }, of));
        }
        return stood;
    }

    /// <summary>
    /// Whoever <paramref name="hold"/> keeps there waits till the planted trees stand with their colliders, everything else growing within
    /// <paramref name="clear"/> m of any of them felled. Whether they all do.
    /// </summary>
    public static IEnumerable<int> Wait(Game.Game game, IReadOnlyList<Stood> trees, float clear, Action hold, Action<bool> standing)
    {
        TerrainStreamer streamer = game.Zone.Streamer;
        var ids = trees.Select(t => t.Id).ToHashSet();
        // (its colliders come in with the columns round whoever nears it: known is enough)
        bool Stand(Stood t) => streamer.SolidsNear(t.Root, 2f + t.Of.Height).Any(s => s.solid.Id == t.Id);
        bool All() => streamer.SolidsReady && trees.All(Stand);
        for (int round = 0; round < 2; round++)
        {
            for (int i = 0; i < 3600 && !All(); i++) { hold(); yield return 0; }
            foreach (var (s, off) in trees.SelectMany(t => streamer.SolidsNear(t.Root, clear, canopies: true)).ToList())
                if (!ids.Contains(s.Id)) game.Zone.Fell(s.Id, s.Center + off);
            for (int i = 0; i < 30; i++) { hold(); yield return 0; }
        }
        standing(All());
    }
}
