using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Music;
using Godot;
using Planets.Gen;
using Slice.Game;
using Slice.Items;
using Slice.Orbit;
using Slice.Player;
using Slice.Surface;
using Slice.Ui;
using Wildlife;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// Off the start world the view is of the world the sleeper is on (root-fix T2.5 slice 3, rules 1 and 12): the wind and rain heard
/// are its own (none in vacuum), the map draws it, the music reads it, a death there leaves its own bag, and its sky's stars stand
/// where its system puts them. MoonTest checks them on a moon, FoldTest at another star, StormyMoonTest on a moon with air.
/// </summary>
public static partial class OffWorld
{
    /// <summary>Out on a world's ground, settled a few seconds (the howl surveys, the sound eases, the music reads its world once a second): each view part read against the world itself.</summary>
    public static IEnumerable<int> ViewReadsHere(Game.Game g, Driver drive, string where)
    {
        SurfaceZone here = g.Local.Body.Zone;
        foreach (int x in drive.Wait(240)) yield return x;
        Heard(g, here, where);
        foreach (int x in Charted(g, drive, here, where)) yield return x;
        Music(g, here, where);
        Stars(g, here, where);
        foreach (int x in DeathBag(g, drive, here, where)) yield return x;
    }

    /// <summary>The wind the howl hears is this world's own at the eye; with no air, no wind or rain is heard at all.</summary>
    static void Heard(Game.Game g, SurfaceZone here, string where)
    {
        Vector3 eye = g.Survivor.WorldEye();
        float own = here.Weather.Sim.WindAt(eye).Length(), start = g.Surface.Weather.Sim.WindAt(eye).Length();
        WindHowl howl = g.Howl;
        SliceAudio a = g.Audio;
        bool ok = here.HasAir
            ? MathF.Abs(howl.Wind - own) <= 0.25f * own + 0.5f
            : howl.Wind == 0f && howl.Level < 0.01f && a.WindLevel < 0.01f && a.RainLevel < 0.01f && here.Sfx.WindDb <= -79f && here.Sfx.RainDb <= -79f;
        Check(ok, $"{where}: the wind heard is this world's own ({(here.HasAir ? "air" : "no air")}): the howl hears {howl.Wind:F1} m/s (its own wind {own:F1} m/s at the eye, the start world's {start:F1}), the howl at {howl.Level:F2}, the wind loop at {a.WindLevel:F2} ({here.Sfx.WindDb:F0} dB), the rain at {a.RainLevel:F2} ({here.Sfx.RainDb:F0} dB)");
    }

    /// <summary>The world map opened here draws this world: its size and wrap, you on it by its size, its vessels.</summary>
    static IEnumerable<int> Charted(Game.Game g, Driver drive, SurfaceZone here, string where)
    {
        g.Menu.OpenMap(MapLevel.World);
        foreach (int x in drive.Wait(10)) yield return x;
        MapLevels levels = g.Menu.Root.Map.Levels;
        var planet = here.Planet;
        Vector3 feet = g.Survivor.WorldFeet;
        var (ux, uz) = levels.You();
        double wx = Mathx.WrapX(feet.X, planet.Width), wz = Mathx.Wrap(feet.Z, planet.Height);
        WorldMapView view = levels.View;
        Check(levels.Shown == here && view != null && view.Width == planet.Width && view.Height == planet.Height && Math.Abs(ux - wx) < 0.01 && Math.Abs(uz - wz) < 0.01 && Math.Abs(view.CentreX - ux) < 1.0,
            $"{where}: the world map draws this world ({levels.Shown?.Name ?? "none"}, {levels.Shown?.Vessels.Count ?? 0} vessels; here {here.Name}, {here.Vessels.Count}): {view?.Width:F0} by {view?.Height:F0} m (its own {planet.Width:F0} by {planet.Height:F0}, the start world's {g.Surface.Planet.Width:F0} by {g.Surface.Planet.Height:F0}), you at {ux:F0}, {uz:F0} (by its size {wx:F0}, {wz:F0}), centred on {view?.CentreX:F0}; its day {here.Days:F3}");
        g.Menu.Close();
        foreach (int x in drive.Wait(2)) yield return x;
    }

    /// <summary>The music plays this world's voice, and reads its ground and time of day where you stand.</summary>
    static void Music(Game.Game g, SurfaceZone here, string where)
    {
        var planet = here.Planet;
        MusicWorld playing = g.Audio.Music.Playing;
        MusicScene scene = MusicScenes.Ground(g);
        Vector3 eye = g.Survivor.WorldEye();
        WorldMap map = planet.Map;
        int cell = map.Index((int)(eye.X / map.WidthMeters * map.Width), (int)(eye.Z / map.HeightMeters * map.Height));
        MusicGround ground = (map.Flags[cell] & CellFlags.Coast) != 0 ? MusicGround.Shore : MusicScenes.GroundOf((Biome)map.Biome[cell]);
        DayPart day = MusicScenes.DayOf(here.Sky.TimeOfDay);
        DroneMood mood = MusicScenes.MoodOf(planet.Spec, bloom: planet.Reading.HollowWorld);
        Check(playing != null && playing.Seed == planet.Spec.Seed && playing.Type == mood && scene.Ground == ground && scene.Day == day && scene.Place != MusicPlace.Bunker,
            $"{where}: the music reads this world: its voice {playing?.Type} from seed {playing?.Seed} (its own {mood} from {planet.Spec.Seed}, the start world's {g.Surface.Planet.Spec.Seed}), the ground {scene.Ground} at {scene.Day} in {scene.Place} (its own {ground} at {day}, {here.Sky.TimeOfDay:F2} of its day)");
    }

    /// <summary>A star of the sky looked for from here stands where this world's sky puts it.</summary>
    static void Stars(Game.Game g, SurfaceZone here, string where)
    {
        var stars = g.Spaceflight.Stars;
        int k = Enumerable.Range(0, stars.View.Direction.Length).First(i => i != stars.Here);
        N.Vector3 c = stars.View.Direction[k];
        var along = new Vector3(c.X, c.Y, c.Z);
        Vector3 Under(PlanetSurface.Skies.SkyRig sky) => (sky.Stars.Field * sky.SkyToStars).Inverse() * along;
        Vector3 seen = g.Spaceflight.LookAlong(c), own = Under(here.Sky);
        string start = g.Surface.Sky == null ? "unmade" : $"{Mathf.RadToDeg(seen.AngleTo(Under(g.Surface.Sky))):F1}°";
        Check(seen.AngleTo(own) < 0.002f,
            $"{where}: a star looked for stands where this world's sky puts it: star {k} at {seen} ({Mathf.RadToDeg(seen.AngleTo(own)):F2}° off its own sky's, {start} off the start world's)");
    }

    /// <summary>A second sleeper dies here carrying things: their bag lies in this world, its rules' size and a sleeper's colour.</summary>
    static IEnumerable<int> DeathBag(Game.Game g, Driver drive, SurfaceZone here, string where)
    {
        Sleeper b = null;
        foreach (int x in drive.Harness.AddSleeper(g.Worlds.WorldKeyOf(here), g.Survivor.WorldFeet + new Vector3(4f, 0f, 3f), s => b = s)) yield return x;
        foreach (var (id, n) in new[] { ("biomass", 7), ("meat", 3), ("air-cell", 2) }) b.Pack.Add(id, n);
        b.Pack.Grid.Reconcile();
        GD.Print("  (set-up: 7 biomass, 3 meat and 2 air-cell into the second sleeper's pack; they die)");
        Lootable bag = null;
        bool met = false;
        void Met(Sleeper s, Creature _, Lootable l) { if (s == b) (met, bag) = (true, l); }
        g.Died += Met;
        b.Hurt(b.Suit.Sim.Data.Vitals.Health.Max * 3, SurvivalVitals.Model.DamageKind.Hit, null);
        for (int i = 0; i < 60 && !met; i++) yield return 0;
        g.Died -= Met;
        int[] size = here.Data.Rules.Containers.Bag;
        Color yours = Lootables.BagColour(CharacterModel.Sleeper.Figure);
        Check(bag != null && here.Loot.All.Contains(bag) && bag.Grid.Columns == size[0] && bag.Grid.Slots.Count == size[0] * size[1] && bag.Colour == yours,
            $"{where}: a sleeper dying here leaves their bag in this world ({(met ? bag == null ? "no bag" : here.Loot.All.Contains(bag) ? "here" : "elsewhere" : "no death met")}): {bag?.Grid.Columns} across, {bag?.Grid.Slots.Count} slots (its rules' {size[0]} by {size[1]}), coloured {bag?.Colour} (a sleeper's {yours})");
        // Back on the start world and off the game: a connected sleeper, dead or not, keeps the world they are on in play, and this one
        // was the test's (FoldTest's fold home found their system still loaded, 607 MB of it).
        drive.Harness.MoveSleeper(b, g.Surface, g.Start);
        b.Connected = false;
    }
}
