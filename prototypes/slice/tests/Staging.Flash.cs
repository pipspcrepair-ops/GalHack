using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using static GalHack.Testing.Checks;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>
/// NaN and Inf pixels in drawn frames (--view=flash; FlashTest runs it as a check, --check=1). Glow spreads such a pixel into a
/// flash, a hard dark block in a white halo: the far flashes of 30 Nov and 1 Dec, the second the galaxy's heart (its disc's
/// maths broke once a pixel was wider than its inner edge). Every frame is probed on the graphics card (<see cref="NanProbe"/>):
/// - the probe's own check: a planted NaN square and an Inf one are seen;
/// - after dark (--time to give the hour), when the galaxy's heart stands highest: the heart looked at straight, zoomed so its
///   disc spans from under a pixel to 24, the eye wandering over a pixel;
/// - every body the sky draws that is up then (worlds, moons, a giant and its ring), the same way, with the galaxy out;
/// - whole turns 1.7 and 40 m up;
/// - the horizon at noon, sunrise and sunset, under the world's own weather and under thick fog, from the ground and a flight's
///   height (the horizon flashes of 3 and 6 Dec). "FLASH" lines; a bad frame names what the sky draws nearest it.
/// </summary>
public sealed partial class Staging
{
    IEnumerable<int> FlashView()
    {
        WeatherKind own = _game.Zone.Weather.Sim.Dominant;
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Visor.Visible = false;
        _game.Hands.Visible = false;
        bool check = _args.ContainsKey("check");
        NanWatch watch = NanProbe.Watch(_game, "flash ");
        watch.Stop = "planted";
        watch.Plant = 30;
        for (int i = 0; i < 120 && watch.Plant > 0; i++) yield return 0;
        for (int i = 0; i < 30; i++) yield return 0;
        bool seen = watch.Seen.Any(s => s.Stop == "planted" && s.Bad.NaN > 0) && watch.Seen.Any(s => s.Stop == "planted" && s.Bad.Inf > 0);
        GD.Print($"FLASH the probe sees a planted NaN and Inf square: {seen} ({watch.Probe.Probed} frames probed)");
        if (check) Check(seen, $"the probe sees a planted NaN square and Inf square ({watch.Seen.Count(s => s.Stop == "planted")} frames)");
        watch.Seen.Clear();

        var sky = _game.Zone.Sky;
        var m = (ShaderMaterial)sky.Environment.Sky.SkyMaterial;
        for (int i = 0; i < 1200 && !m.GetShaderParameter("galaxy_on").AsBool(); i++) yield return 0;
        _game.ClockScale = 0;
        // The heart's way in the sky: the sky looks the galaxy up in its catalogue's frame (star_turn).
        Vector3 Heart() => (m.GetShaderParameter("star_turn").AsBasis().Transposed() * m.GetShaderParameter("galaxy_hole").AsVector3()).Normalized();
        double hour = Num("time", -1);
        if (hour < 0)
        {
            // Full night (the sun 12 degrees under), or failing that dusk (under 8 degrees up), with the heart highest.
            hour = sky.TimeOfDay;
            float best = -2f;
            foreach (float under in new[] { -0.2f, 0.14f })
            {
                for (int k = 0; k < 400; k++)
                {
                    Harness.TimeOfDay(_game.Zone, k / 400.0);
                    sky.Track();
                    if (sky.ToSun.Y < under && Heart().Y > best) (best, hour) = (Heart().Y, k / 400.0);
                }
                if (best > 0.05f) break;
            }
        }
        Harness.TimeOfDay(_game.Zone, hour);
        sky.Track();
        Vector3 sun = sky.ToSun, heart = Heart();
        float hole = m.GetShaderParameter("galaxy_hole_size").AsVector4().Z / m.GetShaderParameter("galaxy_hole").AsVector3().Length();
        string when = System.FormattableString.Invariant($"at {hour:F3} of the day (the sun {Mathf.RadToDeg(MathF.Asin(sun.Y)):F1} degrees up)");
        GD.Print(System.FormattableString.Invariant($"FLASH {_game.World} {when}: the galaxy's heart {Mathf.RadToDeg(MathF.Asin(heart.Y)):F1} degrees up, its disc {Mathf.RadToDeg(hole) * 7200f:F1} arcsec across"));

        Vector3 start = _game.Survivor.WorldFeet;
        float height = _game.GetViewport().GetVisibleRect().Size.Y, wide = _game.Settings.Fov;
        void Zoom(float fov) => (_game.Settings.Fov, _game.Camera.Fov) = (fov, fov);
        // The field of view a disc of this angular radius spans this many pixels in.
        float FovFor(float radius, float px) => Math.Clamp(Mathf.RadToDeg(2f * MathF.Atan(MathF.Tan(radius) * height / px)), 0.5f, wide);
        // Looking at a way, the eye wandering over about a pixel round it.
        Vector3 Near(Vector3 at, int f)
        {
            float pixel = 2f * MathF.Tan(Mathf.DegToRad(_game.Camera.Fov) * 0.5f) / height;
            Vector3 side = MathF.Abs(at.Y) > 0.99f ? Vector3.Right : Vector3.Up.Cross(at).Normalized();
            return at.Rotated(Vector3.Up, pixel * MathF.Sin(f * 0.731f)).Rotated(side, pixel * MathF.Sin(f * 1.37f + 0.4f));
        }
        IEnumerable<int> Settle(Vector3 eye)
        {
            _game.Survivor.PlaceOutside(start.ToNumerics());
            watch.Stop = "settling";
            for (int i = 0; i < 1800 && (i < 120 || !_game.Zone.Streamer.Settled); i++)
            {
                Look(eye, eye + Vector3.Forward);
                yield return 0;
            }
        }
        // A pass of this many drawn frames, every one probed; a bad frame named by what the sky draws nearest it.
        IEnumerable<int> Pass(string pass, Vector3 eye, int frames, Func<int, Vector3> way)
        {
            watch.Stop = pass;
            long from = watch.Probe.Probed;
            for (int f = 0; watch.Probe.Probed - from < frames && f < frames * 20; f++)
            {
                Look(eye, eye + way(f));
                yield return 0;
            }
            for (int i = 0; i < 10; i++) yield return 0; // the last frames' counts back
            var bad = watch.Seen.Where(s => s.Stop == pass && s.Bad.NaN + s.Bad.Inf > 0).ToList();
            string first = "";
            if (bad.Count > 0)
            {
                Vector3 ray = NanWatch.Ray(bad[0].Bad, bad[0].Bad.NaN > 0 ? bad[0].Bad.NaNBox : bad[0].Bad.InfBox);
                var body = sky.Drawn.OrderBy(d => d.Direction.AngleTo(ray)).FirstOrDefault();
                first = System.FormattableString.Invariant($", the first {bad[0].Bad.NaN} NaN and {bad[0].Bad.Inf} Inf px along {ray:F3}: the galaxy's heart {Mathf.RadToDeg(ray.AngleTo(Heart())):F2} degrees off, {body.Body?.Name ?? "no body"} {Mathf.RadToDeg(body.Direction.AngleTo(ray)):F2}");
            }
            GD.Print($"FLASH {pass}: {bad.Count} of {frames} frames with NaN or Inf pixels{first}");
            if (check) Check(bad.Count == 0, $"no NaN or Inf pixel {pass}, {_game.World} {when}: {bad.Count} of {frames} frames{first}");
        }

        Vector3 high = start with { Y = _game.Zone.Grounds.Natural(start.X, start.Z) + 40f };
        foreach (int x in Settle(high)) yield return x;
        if (heart.Y > 0.05f)
            foreach (float px in new[] { 0.5f, 2f, 4f, 8f, 24f, 0f })
            {
                // (0: the player's own field of view, the heart as it is seen.)
                Zoom(px > 0f ? FovFor(hole, px) : wide);
                foreach (int x in Pass(px > 0f ? $"facing the galaxy's heart, its disc {px} px" : "facing the galaxy's heart", high, 60, f => Near(heart, f))) yield return x;
                // --shots=DIR: the heart dead ahead (--tag names the side of an A/B).
                if (!_args.TryGetValue("shots", out string shots) || TakeShot == null || px is not (0f or 4f or 24f)) continue;
                for (int i = 0; i < 10; i++) { Look(high, high + heart); yield return 0; }
                foreach (int x in Shot(System.IO.Path.Combine(shots, $"heart-{(px > 0f ? $"{px}px" : "fov")}-{_game.World.Seed}-{_args.GetValueOrDefault("tag", "shot")}.png"))) yield return x;
            }
        else GD.Print("FLASH the galaxy's heart stays under the horizon after dark here");
        // The bodies the sky draws, biggest first, each at the hour it stands highest after dark (else at all), the galaxy out:
        // what they draw (globes, phases, shadows, a giant's ring) is theirs alone.
        m.SetShaderParameter("galaxy_on", false);
        foreach (var target in sky.Drawn.OrderByDescending(d => d.Angular).Take(6).Select(d => d.Body).ToList())
        {
            (double At, float Up) best = (hour, -2f);
            foreach (float under in new[] { 0.14f, 2f })
            {
                for (int k = 0; k < 200; k++)
                {
                    Harness.TimeOfDay(_game.Zone, k / 200.0);
                    sky.Track();
                    if (sky.ToSun.Y < under && sky.Drawn.FirstOrDefault(d => d.Body == target) is { Body: not null } seenThere && seenThere.Direction.Y > best.Up)
                        best = (k / 200.0, seenThere.Direction.Y);
                }
                if (best.Up > 0.05f) break;
            }
            Harness.TimeOfDay(_game.Zone, best.At);
            sky.Track();
            if (best.Up <= 0.05f || sky.Drawn.FirstOrDefault(d => d.Body == target) is not { Body: not null } shown) continue;
            m.SetShaderParameter("galaxy_on", false);
            foreach (float px in new[] { 1f, 4f, 24f })
            {
                Zoom(FovFor(shown.Angular, px));
                foreach (int x in Pass(System.FormattableString.Invariant($"facing {target.Name} at {best.At:F3}, its disc {px} px"), high, 40, f => Near(shown.Direction, f))) yield return x;
            }
        }
        Harness.TimeOfDay(_game.Zone, hour);
        sky.Track();
        m.SetShaderParameter("galaxy_on", true);
        Zoom(wide);
        Vector3 Turn(int f) => new(MathF.Sin(f * MathF.Tau / 480f), -0.05f, MathF.Cos(f * MathF.Tau / 480f));
        foreach (float up in new[] { 40f, 1.7f })
        {
            Vector3 eye = start with { Y = _game.Zone.Grounds.Natural(start.X, start.Z) + up };
            foreach (int x in Settle(eye)) yield return x;
            foreach (int x in Pass($"turning {up:F1} m up", eye, 480, Turn)) yield return x;
        }

        // The horizon at noon, sunrise and sunset, under the world's own weather and under thick fog (slice 2; owner, 6 Dec: "horizon
        // flashes when playing on tropical planet type", "Time of day may also effect when the nan lights appear"). Where the land,
        // the sea and the far sheet past them meet the sky a pixel is often only partly covered, and under MSAA it is shaded past
        // its triangle (the sheet's fog overflowed there: Globe's seen_distance). From the ground on the highest ground within
        // 1.5 km of the start and from a flight's height over it: at noon facing the way the land out to the horizon lies lowest
        // (the sea, where there is one), sweeping either side; with the sun low, whole turns. The eye wanders over a pixel.
        var planet = _game.Zone.Planet;
        float sea = planet.Map.Spec.Sea.Level;
        float Rise(Vector3 eye, Vector3 way, float d)
        {
            Vector3 p = planet.Canonical(eye + way * d);
            return (MathF.Max(planet.Terrain.Natural(p.X, p.Z), sea) - PlanetSurface.Terrain.TerrainStreamer.RoundSink(d) - eye.Y) / d;
        }
        // The horizon shows along a way when nothing nearer than where the land starts sinking stands as high in the view.
        bool Shows(Vector3 eye, Vector3 way) => Enumerable.Range(1, 39).Max(k => Rise(eye, way, k * 50f))
            < Enumerable.Range(40, 140).Max(k => Rise(eye, way, k * 50f));
        Vector3 hill = Hilltop(start, 1500f);
        var times = new[] { ("noon", HighSun(_game)), ("sunrise", SunUp(_game, setting: false)), ("sunset", SunUp(_game, setting: true)) };
        foreach (float up in new[] { 1.7f, 47f })
        {
            Vector3 eye = hill + Vector3.Up * up;
            Vector3? low = Enumerable.Range(0, 72).Select(k => new Vector3(MathF.Sin(k * MathF.Tau / 72f), 0f, MathF.Cos(k * MathF.Tau / 72f)))
                .Where(w => Shows(eye, w)).OrderBy(w => Enumerable.Range(4, 13).Sum(k => Rise(eye, w, k * 500f))).Cast<Vector3?>().FirstOrDefault();
            if (check) Check(low != null, $"the horizon shows from {up:F1} m over the highest ground near the start, {_game.World}{(low == null ? ": no way out to it of 72" : "")}");
            if (low is not Vector3 way) continue;
            foreach (int x in Settle(eye)) yield return x;
            foreach (WeatherKind weather in new[] { own, WeatherKind.Fog })
            {
                _game.Zone.Weather.Sim.Snap(weather);
                foreach (var (time, at) in times)
                {
                    Harness.TimeOfDay(_game.Zone, at);
                    sky.Track();
                    when = System.FormattableString.Invariant($"at {time}, {at:F3} of the day (the sun {Mathf.RadToDeg(MathF.Asin(sky.ToSun.Y)):F1} degrees up), in {weather}");
                    Func<int, Vector3> look = time == "noon" ? f => Near(way.Rotated(Vector3.Up, 0.5f * MathF.Sin(f * MathF.Tau / 300f)) + Vector3.Down * 0.01f, f)
                        : f => Near(Turn(f * 8 / 5), f);
                    foreach (int x in Pass($"{(time == "noon" ? "facing the horizon" : "turning")} at {time} in {weather}, {up:F1} m up", eye, 300, look)) yield return x;
                }
            }
        }
        _game.FixedCamera = null;
    }
}
