using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Slice.Surface;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The hours the tests' pictures are taken at (U1): <see cref="Harness.Noon"/> leaves a world in the light of its brightest hour, less the
/// hour it is set back by, whatever the run draws; <see cref="Staging.HighSun"/> gives its highest sun and its lowest. Each is held to
/// the world's own sun over the sleeper (<see cref="SurfaceZone.ToSunAt(Vector3, double)"/>), followed through the whole day.
///
/// Every frame of the search is held up (<see cref="Slow"/>), as a big ship or a city being built holds them up: several ticks then go by
/// between one drawn sky and the next.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/NoonTest.tscn   (-Window: with frames drawn)
/// </summary>
public partial class NoonTest : FocusScene
{
    protected override double WatchdogMinutes => 5;

    /// <summary>How far before the brightest hour <see cref="Harness.Noon"/> stops, and how finely an hour is found, both in days.</summary>
    const double Before = 0.04, Fine = 0.006;

    /// <summary>What each frame is held up by while the hour is looked for, ms: over four ticks' worth.</summary>
    const int Slow = 80;
    bool _slow;

    public override void _Process(double delta)
    {
        if (_slow) System.Threading.Thread.Sleep(Slow);
    }

    protected override IEnumerable<int> Scenario()
    {
        var game = new Game.Game { Interactive = false, SkipIntro = true, World = World };
        AddChild(game);
        var drive = new Driver(game);
        foreach (int x in drive.UntilPlaying()) yield return x;
        Harness.Spare(game, "the subject is the sun, not the body");
        game.ClockScale = 0;
        SurfaceZone z = game.Zone;
        Vector3 here = game.Survivor.WorldFeet;

        var (high, low) = Day(z, here);
        for (int go = 1; go <= 3; go++)
        {
            Harness.TimeOfDay(z, Rolled.NextDouble()); // (from any hour)
            foreach (int x in drive.Wait(5)) yield return x;
            _slow = true;
            foreach (int x in Harness.Noon(z)) yield return x;
            _slow = false;
            foreach (int x in drive.Wait(30)) yield return x;
            double now = z.Days - Math.Floor(z.Days), off = Apart(now + Before, high);
            Check(off <= Fine, $"noon for a picture, go {go}: the sky stands an hour before this world's brightest (at {now:F3} of the day, the brightest {high:F3}, so {off * 24:F2} h out; the sun {Up(z, here, now):F0}° up, {Up(z, here, high):F0}° at its highest)");
        }
        double noon = Staging.HighSun(game), night = Staging.HighSun(game, highest: false);
        Check(Apart(noon, high) <= 0.5 / 48 + Fine && Apart(night, low) <= 0.5 / 48 + Fine, $"the hours of the highest sun and the lowest are this world's (at {noon:F3} and {night:F3}, by the sun itself {high:F3} and {low:F3})");
    }

    /// <summary>A day of the sun over a point, a thousand looks at it: the share of the day it stands highest at, and lowest.</summary>
    static (double High, double Low) Day(SurfaceZone z, Vector3 at)
    {
        var looks = Enumerable.Range(0, 1000).Select(k => k / 1000.0).Select(t => (Hour: t, Height: z.ToSunAt(at, Math.Floor(z.Days) + t).Y)).ToList();
        return (looks.MaxBy(l => l.Height).Hour, looks.MinBy(l => l.Height).Hour);
    }

    static float Up(SurfaceZone z, Vector3 at, double hour) => Mathf.RadToDeg(MathF.Asin(Math.Clamp(z.ToSunAt(at, Math.Floor(z.Days) + hour).Y, -1f, 1f)));

    /// <summary>How far apart two hours of the day are, the short way round, in days.</summary>
    static double Apart(double a, double b)
    {
        double d = Math.Abs(a - b) % 1.0;
        return Math.Min(d, 1.0 - d);
    }
}
