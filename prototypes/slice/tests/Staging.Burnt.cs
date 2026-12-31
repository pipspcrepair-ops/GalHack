using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GalHack.Physics.Engine;
using Planets.Gen;
using PoiGenerator.Gen;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>
    /// How a crater's burnt floor and thrown spoil have faded (--view=burnt --out=DIR; start the world with --fall orbital_bombardment and
    /// --layer age.century for old craters, age.recent for fresh ones): the biggest dry craters of the world's wars that still have some dead ground
    /// left (--most=0.5: burnt no more than half as hard as when fresh), each from 12 m over its rim, from 90 m up, and on the World map. The same ones on the same seed, before and after a change to the ground's colours.
    /// </summary>
    IEnumerable<int> BurntView()
    {
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Visor.Visible = false;
        var world = _game.Surface.Planet;
        string dir = _args.GetValueOrDefault("out", "burnt");
        System.IO.Directory.CreateDirectory(dir);
        double W = world.Width, H = world.Height;
        float High(float x, float z) => world.Terrain.Natural(Mathx.WrapX(x, W), Mathx.Wrap(z, H));
        float most = (float)Num("most", 99); // (how hard its floor may still be burnt, 1 as when fresh)
        // (In daylight latitudes, off the water; no other crater's middle inside it.)
        var picks = world.Blasts.Where(s => s.Bowl && !s.Site && s.Burnt > 0.03f && s.Burnt <= most && Math.Abs(s.Z - H / 2) < H * 0.3 && !world.Map.Has(world.Map.CellAt(s.X, s.Z), CellFlags.Water))
            .OrderByDescending(s => s.Crater).Take(2).ToList();
        GD.Print($"BURNT {_game.World}: age {world.Reading.Age:F2}, {world.Blasts.Count(s => s.Bowl)} craters, {picks.Count} picked; how burnt, by tenths: {string.Join(' ', Enumerable.Range(0, 11).Select(t => world.Blasts.Count(s => s.Bowl && (int)(s.Burnt * 10f) == t)))}");
        for (int k = 0; k < picks.Count; k++)
        {
            Strike s = picks[k];
            Vector3 gz = world.NearestCopy(new Vector3((float)s.X, 0f, (float)s.Z), _game.Survivor.WorldFeet);
            gz.Y = High(gz.X, gz.Z);
            GD.Print($"BURNT {k}: {s}, dead ground back to {s.Faded:F1} m ({s.Faded / s.Crater:F2} of its radius)");
            foreach (var (tag, back, up) in new[] { ("rim", s.Crater * 1.7f + 6f, 12f), ("air", s.Crater * 1.2f + 20f, 60f + s.Crater) })
            {
                Vector3 feet = gz + new Vector3(0.6f, 0f, 0.8f) * back;
                feet.Y = High(feet.X, feet.Z) + 0.3f;
                _game.Survivor.PlaceOutside(feet.ToNumerics());
                Vector3 eye = feet + Vector3.Up * up;
                _game.FixedCamera = new Transform3D(Basis.LookingAt(gz - eye, Vector3.Up), eye);
                foreach (int x in _drive.UntilSettled()) yield return x;
                Harness.TimeOfDay(_game.Zone, HighSun(_game));
                foreach (int x in _drive.Wait(120)) yield return x;
                GD.Print($"BURNT {k} {tag}: {_game.GetViewport().GetTexture().GetImage().SavePng($"{dir}/{k}-{tag}.png")}");
            }
        }
        _game.FixedCamera = null;
        if (picks.Count == 0) yield break;
        Slice.Ui.MapLevels levels = _game.Menu.Root.Map.Levels;
        _game.Menu.OpenMap(Slice.Ui.MapLevel.World);
        for (int i = 0; i < 150; i++) yield return 0;
        if (levels.View == null) yield break;
        (levels.View.CentreX, levels.View.CentreZ, levels.View.MetresPerPixel) = (picks[0].X, picks[0].Z, 0.5);
        levels.View.Settle();
        for (int i = 0; i < 40; i++) yield return 0;
        GD.Print($"BURNT map: {_game.GetViewport().GetTexture().GetImage().SavePng($"{dir}/map.png")}");
    }
}
