using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using Planets.Gen;
using PlanetSurface.Skies;
using Slice.Game;
using Slice.Surface;
using Slice.Worlds;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>
/// What a world's life does to its look (--view=living), on one world of the run's own galaxy, gone to by the game's own travel:
/// --body=STAR,SEED names it (a star's index and its body's seed), or --want=dead|glow|pine takes the nearest to the start that has it.
/// Shots: its ground by day, the biggest stand of pine where it has one, and the nearest shore of its sea by day and at midnight.
/// </summary>
public sealed partial class Staging
{
    IEnumerable<int> LivingView()
    {
        var galaxy = _game.Place.Galaxy;
        bool Light(Orbiter b) => b.Spec is { HighGravity: false } s && s.Air.Present && b.Anchor.Has(Layer.Surface);
        bool Wants(PlanetSpec s) => _args.GetValueOrDefault("want", "dead") switch
        {
            "glow" => s.Life == Life.Alien && s.Sea.Liquid is not (Liquid.None or Liquid.Lava) && s.Water > 0.2f && ClimateField.Of(s).BaseC > Liquids.Get(s.Sea.Liquid).FreezeC + 10,
            "pine" => s.Life == Life.Native && BiomeRules.BandsOf(ClimateField.Of(s)).Bands.Contains(Biome.PineForest),
            _ => s.Life == Life.None,
        };
        Orbiter to = _args.TryGetValue("body", out string named)
            ? StarSystem.Of(galaxy, int.Parse(named.Split(',')[0]), Requirements.None).Bodies.First(b => b.Spec?.Seed.ToString() == named.Split(',')[1])
            : galaxy.Neighbours(_game.Place.Star, 60f).SelectMany(i => StarSystem.Of(galaxy, i, Requirements.None).Bodies).First(b => b.Spec != null && Light(b) && Wants(b.Spec));
        GD.Print($"LIVING body {galaxy.Neighbours(_game.Place.Star, 60f).Append(_game.Place.Star).FirstOrDefault(i => StarSystem.Of(galaxy, i, Requirements.None).Bodies.Any(b => b.Spec?.Seed == to.Spec.Seed), -1)},{to.Spec.Seed} {to.Name}: {to.Spec}, life {to.Spec.Life}, {to.Spec.Sea.Liquid}");
        foreach (int x in _drive.Harness.Travel(WorldKey.At(_game.World.Seed, to.Anchor, Layer.Surface))) yield return x;
        SurfaceZone world = _game.Zone;
        var planet = world.Planet;
        _game.Visor.Visible = false;
        world.Wildlife.Frozen = true;
        world.Weather.Sim.Snap(WeatherKind.Clear);
        _game.ClockScale = 0;
        Vector3 start = _game.Survivor.WorldFeet;

        foreach (int x in LivingShot("ground", start + new Vector3(120f, 0f, 90f), null, night: false)) yield return x;
        if (NearestCell(start, k => planet.Map.Biome[k] == (byte)Biome.PineForest, 8) is Vector3 pines)
            foreach (int x in LivingShot("pines", pines, null, night: false)) yield return x;
        // Dry ground with the sea within a map cell of it.
        if (NearestCell(start, k => planet.Map.AboveSea(k) < -2f, 0) is Vector3 sea)
        {
            Vector3 shore = sea;
            Vector3 back = (start - sea) with { Y = 0f };
            for (int i = 0; i < 4000 && world.Grounds.Natural(shore.X, shore.Z) < planet.Map.Spec.Sea.Level + 1.5f; i += 4) shore = sea + back.Normalized() * i;
            foreach (int x in LivingShot("shore", shore, sea, night: false)) yield return x;
            foreach (int x in LivingShot("shore-night", shore, sea, night: true)) yield return x;
        }
        else GD.Print("LIVING shore: no sea on this world");
    }

    /// <summary>The middle of the nearest map cell of this kind with so many like it round it, or null.</summary>
    Vector3? NearestCell(Vector3 from, Func<int, bool> fits, int round)
    {
        var planet = _game.Zone.Planet;
        WorldMap map = planet.Map;
        Vector3? best = null;
        float near = float.MaxValue;
        for (int k = 0; k < map.Count; k++)
        {
            if (!fits(k)) continue;
            int x = k % map.Width, z = k / map.Width, like = 0; // (both ways wrap)
            for (int dz = -1; dz <= 1 && round > 0; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    if (fits(map.Index(x + dx, z + dz))) like++;
            if (like < round) continue;
            Vector3 at = planet.NearestCopy(new Vector3((float)map.CellX(x), 0f, (float)map.CellY(z)), from);
            float d = new Vector2(at.X - from.X, at.Z - from.Z).Length();
            if (d < near) (near, best) = (d, at);
        }
        return best;
    }

    IEnumerable<int> LivingShot(string tag, Vector3 at, Vector3? look, bool night)
    {
        SurfaceZone world = _game.Zone;
        _game.FixedCamera = null;
        _game.Survivor.PlaceOutside(Feet(at).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.Wait(240)) yield return x;
        if (night) Harness.TimeOfDay(world, MidnightAt());
        else foreach (int x in Harness.Noon(world)) yield return x;
        world.Sky.Track();
        Vector3 way = look is Vector3 l ? ((l - at) with { Y = 0f }).Normalized() : Open(at, Vector3.Right, 3f);
        Vector3 eye = world.Grounds.NaturalAt(at.X, at.Z) + Vector3.Up * 3f;
        _game.FixedCamera = new Transform3D(Basis.LookingAt((way + Vector3.Down * 0.12f).Normalized(), Vector3.Up), eye);
        foreach (int x in _drive.Wait(120)) yield return x;
        GD.Print($"LIVING {tag}: biome {world.Planet.Palette.BiomeAt(Mathx.WrapX(at.X, world.Planet.Width), Mathx.Wrap(at.Z, world.Planet.Height))}, {world.Planet.Map.Spec.Life}");
        Snap(tag);
        _game.FixedCamera = null;
    }
}
