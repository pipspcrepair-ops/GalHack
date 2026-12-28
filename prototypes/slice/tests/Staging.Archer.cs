using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using Slice.Surface;
using Wildlife;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>
    /// --view=archer --dir=DIR: one archer of the world's own people in a real fight, filmed from beside them: every tick from
    /// a second before a shot to a second and a half after it, with what the body says of its string and arrow at each (printed). STAGING: the two bands are
    /// put down near you, the raiders with bows.
    /// </summary>
    IEnumerable<int> ArcherView()
    {
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        foreach (int x in _drive.UntilSettled()) yield return x;
        _game.Survivor.PlaceOutside((FlatSpot(_game.Survivor.WorldFeet, (float)Num("off", 120)) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in Daylight()) yield return x;
        WildlifePatch patch = _game.Zone.Wildlife;
        foreach (int x in Settled(patch)) yield return x;
        patch.Frozen = false;
        _game.Visor.Visible = false;
        double max = _game.Suit.Sim.Data.Vitals.Health.Max;
        Vector3 feet = _game.Survivor.WorldFeet, fwd = Openest(feet), side = fwd.Cross(Vector3.Up).Normalized();
        Clear(patch, feet, fwd, 60f);
        var raiders = Enumerable.Range(0, 4).Select(i => patch.Life.People.Person(Hash.Of(patch.Life.World.Seed, 911 + (ulong)i), PersonRole.Raider, Occupancy.Raider)).ToList();
        raiders[0].Hosts = raiders;
        Species other = BandKind(patch.Life, armed: true);
        foreach (Species r in raiders) r.Figure.Prop = "bow";
        List<Creature> a = Band(patch, raiders[0], feet + fwd * 26f + side * 9f, Stance.Hostile, feet + fwd * 26f - side * 4f);
        List<Creature> b = Band(patch, other, feet + fwd * 22f - side * 9f, Stance.Wary, feet + fwd * 22f + side * 4f);
        foreach (Creature m in b) m.Nerve = MathF.Max(m.Nerve, 0.8f);
        var film = new Queue<(Image Shot, string Said)>();
        Creature star = null;
        int since = -1, tick = 0;
        bool was = false;
        for (int i = 0; i < 60 * 60; i++)
        {
            _game.Suit.Vitals.Health = max;
            foreach (Creature m in b) if (m.Alive) m.Health = MathF.Max(m.Health, 1f);
            if (star == null || !star.Alive) { star = a.FirstOrDefault(m => m.Alive && m.WantAim > 0.6f); film.Clear(); was = star?.Loosed ?? false; }
            if (star != null)
            {
                Vector3 at = patch.WorldOf(star) + Vector3.Up * 1.35f, line = star.Forward, off = line.Cross(Vector3.Up).Normalized();
                Vector3 eye = at + off * 2.2f + line * 0.9f + Vector3.Up * 0.25f;
                _game.FixedCamera = new Transform3D(Basis.LookingAt((at + line * 0.2f - eye).Normalized(), Vector3.Up), eye);
                yield return 0;
                var rig = star.Rig as HumanRig;
                film.Enqueue((_game.GetViewport().GetTexture().GetImage(), $"tick {tick++}: aim {star.WantAim:F2}, drawn {rig?.Drawn}, loosed {star.Loosed}, shots {_game.Arms.People.Shots}"));
                if (since < 0 && film.Count > 45) film.Dequeue();
                if (since < 0 && star.Loosed && !was) since = 0;
                was = star.Loosed;
                if (since >= 0 && ++since > 100) break;
            }
            else yield return 0;
        }
        _game.FixedCamera = null;
        if (since < 0) { GD.Print("(no archer shot)"); yield break; }
        string dir = _args.GetValueOrDefault("dir", ".");
        int n = 0;
        foreach (var (shot, said) in film)
        {
            shot.SavePng($"{dir}/{n:D3}.png");
            GD.Print($"FILM {n++} {said}");
        }
    }
}
