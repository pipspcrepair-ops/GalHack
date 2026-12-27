using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using Slice.Places;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// The world's lone trader or scout (whichever its roll gives), from the ground: landed by its home place, passing overhead in
/// daylight, passing over at night with its lights on, and at night from about 800 m. Frames into --dir (skyship-landed,
/// skyship-overhead, skyship-night, skyship-night-far).
/// </summary>
public sealed partial class Staging
{
    /// <summary>
    /// The world's ship coming in, seen from outside the bunker: as it turns up, half way to where it puts down, close to it, and landed
    /// (skyship-in-far, -half, -near, -down).
    /// </summary>
    IEnumerable<int> SkyshipIn()
    {
        string dir = _args.GetValueOrDefault("dir", ".");
        System.IO.Directory.CreateDirectory(dir);
        _game.Visor.Visible = false;
        var sky = _game.Zone.Traffic;
        Harness.TimeOfDay(_game.Zone, HighSun(_game));
        _game.ClockScale = 0;
        for (int i = 0; i < 3600 && !sky.Rolled; i++) yield return 0;
        if (sky.Ship is not { } ship) { GD.PrintErr($"skyship: none ({sky.Missing ?? "its world's roll gives it none"})"); yield break; }
        Vessel v = ship.Vessel;
        Vector3 At() => v.Body.InParentPosition.ToGodot();
        Vector3 stands = SkyGround(_game.Survivor.WorldFeet + new Vector3(0f, 0f, 14f), 4f), spot = ship.Spot.ToGodot();
        float whole = MathX.Flat(v.Body.InParentPosition - ship.Spot).Length();
        int came = 0;
        foreach (var (name, share) in new[] { ("far", 1f), ("half", 0.5f), ("near", 0.06f), ("down", -1f) })
        {
            for (; came < 60 * 60 * 8 && ship.Phase != SkyPhase.Landed && MathX.Flat(v.Body.InParentPosition - ship.Spot).Length() > whole * share; came++)
            {
                _game.FixedCamera = SkyLook(stands, At());
                yield return 0;
            }
            // From where the sleeper came out, and from 60 m off the spot itself: what a town's folk would see of it.
            Vector3 by = SkyGround(spot + (stands - spot).Normalized() * 60f, 2f);
            GD.Print($"skyship: coming in, {name}: {ship.Phase}, {stands.DistanceTo(At()):F0} m off, {v.AboveGround:F0} m up, {came / 60} s after it turned up");
            foreach (var (from, eye) in new[] { ("sleeper", stands), ("spot", by) })
            {
                for (int i = 0; i < 6; i++)
                {
                    _game.FixedCamera = SkyLook(eye, At());
                    yield return 0;
                }
                foreach (int x in Shot($"{dir}/skyship-in-{name}-{from}.png")) yield return x;
            }
        }
        _game.FixedCamera = null;
    }

    IEnumerable<int> SkyshipView()
    {
        string dir = _args.GetValueOrDefault("dir", ".");
        System.IO.Directory.CreateDirectory(dir);
        _game.Zone.Wildlife.Frozen = true;
        _game.Visor.Visible = false;
        for (int i = 0; i < 3600 && !_game.Zone.Traffic.Rolled; i++) yield return 0;
        Skyship ship = _game.Zone.Traffic.Ship;
        if (ship == null) { GD.PrintErr($"skyship: none ({_game.Zone.Traffic.Missing ?? "its world's roll gives it none"})"); yield break; }
        Vessel v = ship.Vessel;
        for (int i = 0; i < 60 * 60 * 8 && ship.Phase != SkyPhase.Landed; i++) yield return 0; // (it flies in to its home first: the view "skyship-in")
        ship.Stay(120f); // landed for the first shot
        var sky = _game.Zone.Sky;
        Harness.TimeOfDay(_game.Zone, HighSun(_game));
        _game.ClockScale = 0;

        // Landed by its home place: from the ground off its flank, the place beyond it.
        Vector3 at = v.Body.InParentPosition.ToGodot(), home = _game.Zone.Traffic.CentreOf(ship.At, v.Body.InParentPosition).ToGodot();
        Vector3 away = (at - home) with { Y = 0f };
        away = away.LengthSquared() > 1f ? away.Normalized() : Vector3.Back;
        Vector3 side = away.Cross(Vector3.Up).Normalized();
        Vector3 eye = SkyGround(at + away * 26f + side * 14f, 1.7f);
        foreach (int x in SkyHold(eye, () => v.Body.InParentPosition.ToGodot() + Vector3.Up * 1.5f, 300)) yield return x;
        GD.Print($"skyship: landed {ship.Phase}, {eye.DistanceTo(v.Body.InParentPosition.ToGodot()):F0} m off, by {ship.At?.Family.Name}");
        foreach (int x in Shot($"{dir}/skyship-landed.png")) yield return x;

        // Overhead in daylight, then at night with its lights.
        Skyship.WaitScale = 0.05f;
        ship.Stay(0f);
        foreach (var (name, time) in new[] { ("overhead", HighSun(_game)), ("night", HighSun(_game, highest: false)) })
        {
            Harness.TimeOfDay(_game.Zone, time);
            for (int i = 0; i < 60 * 240 && ship.Phase is not (SkyPhase.Cruising or SkyPhase.Approaching); i++)
            {
                _game.FixedCamera = null;
                yield return 0;
            }
            // On the ground where it will be in a while, looking up at it as it comes over.
            N.Vector3 p = v.Body.InParentPosition, vel = MathX.Flat(v.Body.InParentVelocity);
            Vector3 under = SkyGround((p + vel * 9f).ToGodot() + side * 25f, 1.7f);
            foreach (int x in SkyHold(under, () => v.Body.InParentPosition.ToGodot(), 60)) yield return x;
            foreach (int x in Open(under, v.Body.InParentPosition.ToGodot(), q => under = q)) yield return x;
            for (int i = 0; i < 60 * 20 && MathX.Flat(v.Body.InParentPosition - under.ToNumerics()).Length() > 90f; i++)
            {
                _game.FixedCamera = SkyLook(under, v.Body.InParentPosition.ToGodot());
                yield return 0;
            }
            GD.Print($"skyship: {name} {ship.Phase}, {under.DistanceTo(v.Body.InParentPosition.ToGodot()):F0} m off, {v.AboveGround:F0} m up, lights {(v.LightsOn ? "on" : "off")}, daylight {sky.Daylight:F2}");
            _game.FixedCamera = SkyLook(under, v.Body.InParentPosition.ToGodot());
            foreach (int x in Shot($"{dir}/skyship-{name}.png")) yield return x;
        }
        // At night from about 800 m off: its lamps carry as far points, as a town's do.
        Vector3 off = SkyGround(v.Body.InParentPosition.ToGodot() + side * 800f, 1.7f);
        foreach (int x in SkyHold(off, () => v.Body.InParentPosition.ToGodot(), 150)) yield return x;
        foreach (int x in Open(off, v.Body.InParentPosition.ToGodot(), q => off = q)) yield return x;
        _game.FixedCamera = SkyLook(off, v.Body.InParentPosition.ToGodot());
        GD.Print($"skyship: night-far {ship.Phase}, {off.DistanceTo(v.Body.InParentPosition.ToGodot()):F0} m off, {v.AboveGround:F0} m up, lights {(v.LightsOn ? "on" : "off")}");
        foreach (int x in Shot($"{dir}/skyship-night-far.png")) yield return x;
        _game.FixedCamera = null;
    }

    /// <summary>
    /// The nearest point to this one with no tree, rock or crown of the terrain's scatter within 12 m (worked out as the
    /// ship's landings do) and the ground below the line from it to <paramref name="look"/>, for a camera to stand on.
    /// </summary>
    IEnumerable<int> Open(Vector3 p, Vector3 look, Action<Vector3> set)
    {
        for (float r = 0f; r < 240f; r += 8f)
            for (int k = 0; k < (r == 0f ? 1 : 12); k++)
            {
                Vector3 q = SkyGround(p + new Vector3(MathF.Cos(k * 0.52f), 0f, MathF.Sin(k * 0.52f)) * r, 1.7f);
                var src = _game.Zone.Planet.Source;
                if (q.Y - 1.7f < src.WaterLevel + 0.5f || src.WaterSurfaceAt(Planets.Gen.Mathx.WrapX(q.X, _game.Zone.Planet.Width), Planets.Gen.Mathx.Wrap(q.Z, _game.Zone.Planet.Height), out _)) continue; // dry ground
                List<PlanetSurface.Terrain.FloraSolid> near;
                while ((near = _game.Zone.Scatter.Near(q.ToNumerics(), 12f)) == null) yield return 0;
                // Over the ground all the way, and no tree or rock within 8 m of the line for its first 200 m (where a crown would hide it).
                bool seen = true;
                for (float s = 0.05f; s < 0.95f && seen; s += 0.05f)
                {
                    Vector3 on = q.Lerp(look, s);
                    seen = _game.Zone.Grounds.Natural(on.X, on.Z) < on.Y - 1f;
                }
                for (float d = 10f; seen && d < MathF.Min(200f, q.DistanceTo(look)); d += 12f)
                {
                    List<PlanetSurface.Terrain.FloraSolid> line;
                    while ((line = _game.Zone.Scatter.Near((q + (look - q).Normalized() * d).ToNumerics(), 8f)) == null) yield return 0;
                    seen = line.Count == 0;
                }
                if (near.Count == 0 && seen) { set(q); yield break; }
            }
    }

    Vector3 SkyGround(Vector3 p, float up) => p with { Y = _game.Zone.Grounds.Natural(p.X, p.Z) + up };

    static Transform3D SkyLook(Vector3 eye, Vector3 at) => new(Basis.LookingAt((at - eye).Normalized(), Vector3.Up), eye);

    /// <summary>The sleeper stood just behind an eye (so the ground and places stream in there), the camera at it looking at a moving point for a while.</summary>
    IEnumerable<int> SkyHold(Vector3 eye, Func<Vector3> at, int ticks)
    {
        Vector3 back = (eye - at()) with { Y = 0f };
        back = back.LengthSquared() > 0.01f ? back.Normalized() : Vector3.Back;
        _game.Survivor.PlaceOutside(SkyGround(eye + back * 3f, 0.2f).ToNumerics());
        for (int i = 0; i < ticks; i++)
        {
            _game.FixedCamera = SkyLook(eye, at());
            yield return 0;
        }
    }
}
