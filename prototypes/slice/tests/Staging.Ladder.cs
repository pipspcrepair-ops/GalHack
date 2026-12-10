using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Poi;
using Slice.Game;
using Slice.Places;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>
/// A place's ladder from its foot (T1.9's proof): the nearest place of a family (--family), the sleeper set on the floor at one
/// of its ladders' foot, the look on its rungs (foot.png); then W into it, as a player walks onto one, and from behind
/// (third person) a moment later (on.png). --out=DIR; --ladder=N: the place's Nth ladder with a floor at its foot (0).
/// </summary>
public sealed partial class Staging
{
    IEnumerable<int> LadderFoot()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.42));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        string dir = _args.GetValueOrDefault("out", "ladder");
        PoiSite site = Named();
        foreach (int x in GoTo(site, Gate(site) + Vector3.Up * 0.1f)) yield return x;
        Place p = _game.Zone.Places.PlaceOf(site);
        ClimbTest.Run run = ClimbTest.Runs(p).Where(r => r.Foot != null).ElementAt((int)Num("ladder", 0));
        Vector3 foot = PlaceWalk.Feet(p, run.Foot.Value), column = p.ToWorld(new Vector3(run.Low.X + 0.5f, run.Low.Y, run.Low.Z + 0.5f));
        _game.Survivor.PlaceOutside((foot + Vector3.Up * 0.05f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;
        Vector3 Rungs() => column + Vector3.Up * (_game.Survivor.WorldEye().Y - column.Y);
        foreach (int x in _drive.LookAt(Rungs(), 20)) yield return x;
        GD.Print($"ladder {run.Low}..{run.High}: at its foot, feet {p.FromWorld(_game.Survivor.WorldFeet):F2} (its foot's floor {run.Low.Y}), climb {_game.Survivor.Legs.Climb}");
        foreach (int x in Shot($"{dir}/foot.png")) yield return x;
        for (int t = 0; t < 50; t++)
        {
            _drive.Face(Rungs());
            _game.Controls.Hold(Key.W, true);
            yield return 0;
        }
        _game.Controls.Hold(Key.W, false);
        GD.Print($"ladder {run.Low}..{run.High}: W into it, feet {p.FromWorld(_game.Survivor.WorldFeet):F2}, climb {_game.Survivor.Legs.Climb}");
        _game.ThirdPerson = true;
        foreach (int x in _drive.LookAt(Rungs(), 30)) yield return x;
        foreach (int x in Shot($"{dir}/on.png")) yield return x;
    }
}
