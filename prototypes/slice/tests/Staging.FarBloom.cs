using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using Planets.Gen;
using PlanetSurface.Poi;
using Slice.Vessels;
using DustStorm = Weather.Model.DustStorm;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>
/// Far lamps on this renderer (--view=farbloom; owner, 23 Nov: on Forward+ far lamp points bloomed into big white blobs that
/// flickered with every camera move, by day and at dusk). Frames go in --dir, each named by the renderer:
/// - a lived-in place's lamps from 200 m and 1 km, by day and at dusk (and at night, measured only): the HDR value the lamps reach
///   (read at 1/32 exposure, glow off), the bright pixels round them with each part taken out in turn (glow, the far points, the real
///   lamps, the lit faces, anti-aliasing), and a 2 s pan past them, 60 frames, with each lamp's light and white pixels traced frame by frame;
/// - the same world's look on both renderers: a meadow, the sun's sky, fog, a dust storm, a ship and the place close up, a shore.
/// Prints FARBLOOM lines.
/// </summary>
public sealed partial class Staging
{
    IEnumerable<int> FarBloomView()
    {
        string dir = _args.GetValueOrDefault("dir", "farbloom");
        Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1920, 1080)); // the owner's 1080p screen
        string r = RenderingServer.GetCurrentRenderingMethod() == "forward_plus" ? "fplus" : RenderingServer.GetCurrentRenderingMethod();
        int drawn = 0;
        Action count = () => drawn++;
        RenderingServer.FramePostDraw += count;
        var sky = _game.Zone.Sky;
        var sim = _game.Zone.Weather.Sim;
        var env = sky.Environment;
        var world = _game.Zone.Planet;
        FarLights far = _game.Zone.Pois.Far;
        sky.Paused = true;
        sim.Snap(WeatherKind.Clear);
        _game.Visor.Visible = false;
        _game.Hands.Visible = false;
        Vector3 start = _game.Survivor.WorldFeet;
        double noon = HighSun(_game);
        // Dusk: the evening hour the sun stands 3 degrees under the horizon.
        double dusk = noon;
        for (double t = noon; t < noon + 0.5; t += 0.001)
            if (sky.SunAt(t % 1.0).Y < MathF.Sin(Mathf.DegToRad(-3f))) { dusk = t % 1.0; break; }
        double night = HighSun(_game, highest: false);
        GD.Print($"FARBLOOM {r}: {DisplayServer.WindowGetSize()} window, aa {_game.Settings.Aa}, tonemap {env.TonemapMode}, glow threshold {env.GlowHdrThreshold} cap {env.GlowHdrLuminanceCap} bloom {env.GlowBloom}; noon {noon:F3}, dusk {dusk:F3}, night {night:F3}");

        // Each frame drawn after the camera moved there (the read-back is the last frame drawn).
        IEnumerable<int> Drawn(int frames = 2)
        {
            int was = drawn;
            for (int i = 0; i < 600 && drawn < was + frames; i++) yield return 0;
        }
        IEnumerable<int> At(Vector3 eye, Vector3 look, double time, int settle = 150)
        {
            Vector3 back = (eye - look) with { Y = 0f };
            _game.Survivor.PlaceOutside(((eye with { Y = _game.Zone.GroundAt(eye.X, eye.Z).Y + 0.3f }) + back.Normalized() * 3f).ToNumerics());
            sky.TimeOfDay = time;
            for (int i = 0; i < settle || !_game.Zone.Streamer.Settled && i < 1800; i++) { Look(eye, look); yield return 0; }
        }
        IEnumerable<int> Snap(string name)
        {
            foreach (int x in Shot(Path.Combine(dir, $"{name}-{r}.png"))) yield return x;
        }
        string When(double t) => t == noon ? "day" : t == dusk ? "dusk" : "night";

        // ---- The look on both renderers ----
        Vector3 Ahead(Vector3 from, float bearing, float off) => from + new Vector3(MathF.Sin(bearing), 0f, MathF.Cos(bearing)) * off;
        Vector3 Ground(Vector3 p) => p with { Y = _game.Zone.GroundAt(p.X, p.Z).Y };
        Vector3 meadow = start + Vector3.Up * 1.7f;
        foreach (int x in At(meadow, Ground(Ahead(start, 0.6f, 80f)) + Vector3.Up * 1f, noon)) yield return x;
        foreach (int x in Snap("meadow-day")) yield return x;
        // The sun's sky, the sun 15 degrees up (its disc is meant to be the brightest thing in sight).
        double morning = noon;
        for (double t = noon; t > noon - 0.5; t -= 0.001)
            if (sky.SunAt((t + 1.0) % 1.0).Y < MathF.Sin(Mathf.DegToRad(15f))) { morning = (t + 1.0) % 1.0; break; }
        sky.TimeOfDay = morning;
        Vector3 sun = sky.SunAt(morning);
        foreach (int x in At(meadow, meadow + (sun with { Y = sun.Y * 0.6f }) * 100f, morning)) yield return x;
        foreach (int x in Snap("sun-15deg")) yield return x;
        sim.Snap(WeatherKind.Fog);
        foreach (int x in At(meadow, Ground(Ahead(start, 0.6f, 80f)) + Vector3.Up * 1f, noon, 300)) yield return x;
        foreach (int x in Snap("fog-day")) yield return x;
        sim.Snap(WeatherKind.Clear);

        // A ship set down near the start, close up, by day and at dusk (its lamps lit).
        Vector3 pad = Play.FlatSpot(start, 40f, 0.6f, 0.4f, span: 14f);
        Playthrough.Clearing(_game.Zone, pad, 30f);
        Vessel ship = Vessel.Spawn(_game.Zone, CoreCraft.Skiff(_game.Zone.Data), (pad + Vector3.Up * 3f).ToNumerics(), 0f, landed: true);
        ship.Settle();
        Vector3 shipAt = ship.Body.Position.ToGodot();
        foreach (double t in new[] { noon, dusk })
        {
            foreach (int x in At(shipAt + new Vector3(7f, 3f, 7f), shipAt, t)) yield return x;
            foreach (int x in Snap($"ship-{When(t)}")) yield return x;
        }

        // ---- The lamps ----
        // The town (the lived-in places' brightest cluster, as the night view takes it) within 6 km, else the lived-in place with the most far points.
        Vector3 Near(double x, double z) => world.NearestCopy(new Vector3((float)x, 0f, (float)z), start) with { Y = world.GroundHeight(Mathx.WrapX(x, world.Width), Mathx.Wrap(z, world.Height)) };
        Vector3 Middle(PoiSite s) => Near((s.Footprint.Min.X + s.Footprint.Max.X + 1) * 0.5, (s.Footprint.Min.Z + s.Footprint.Max.Z + 1) * 0.5);
        FarLights.Glow? town = FarLights.Clusters(world.Pois, world.Width, world.Height).Where(g => Near(g.X, g.Z).DistanceTo(start) < 6000f)
            .OrderByDescending(g => g.Strength / (1f + Near(g.X, g.Z).DistanceTo(start) / 3000f)).Cast<FarLights.Glow?>().FirstOrDefault();
        for (int i = 0; i < 1800 && town == null && !far.Of.Any(o => o.Value.Lived && o.Value.Count >= 6); i++) yield return 0;
        PoiSite best = far.Of.Where(o => o.Value.Lived && o.Value.Count > 0).OrderByDescending(o => o.Value.Count).Select(o => o.Key).FirstOrDefault();
        if (town == null && best == null)
        {
            GD.Print("FARBLOOM: nobody lives near enough on this world to keep lamps");
            RenderingServer.FramePostDraw -= count;
            yield break;
        }
        Vector3 mid = town is { } g ? Near(g.X, g.Z) : Middle(best);
        GD.Print(town is { } t0 ? $"FARBLOOM {r}: a town of {t0.Places} places, strength {t0.Strength:F2}, {mid.DistanceTo(start):F0} m off" : $"FARBLOOM {r}: no town; {best.Name} ({best.State}) {mid.DistanceTo(start):F0} m off");
        // Every far point counts (those off screen or out are left out where they are measured).
        List<Vector3> Points(Vector3 eye) => Enumerable.Range(0, far.PointCount).Select(i => PointAt(far, i, eye)).ToList();

        var lamps = new List<Light3D>();
        foreach (Node n in _game.Zone.Pois.FindChildren("*", "Light3D", true, false)) if (n is Light3D l) lamps.Add(l);
        var faces = _game.Zone.Pois.FindChildren("Lit", "MeshInstance3D", true, false).Cast<MeshInstance3D>().ToList();
        GD.Print($"FARBLOOM {r}: {lamps.Count} real lights under the places ({lamps.Count(l => l.DistanceFadeEnabled)} fade from {FarLights.FadeBegin} m), {faces.Count} lit faces, {far.PointCount} far points");

        foreach (float range in new[] { 200f, 1000f })
        {
            // Over the trees, as from a hill or low flight.
            Vector3 eye = Clear(mid, range, range < 500f ? 15f : 30f);
            Vector3 look = mid + Vector3.Up * 4f;
            foreach (double t in new[] { noon, dusk, night })
            {
                string tag = $"{range:F0}m-{When(t)}";
                foreach (int x in At(eye, look, t, 300)) yield return x;
                var points = Points(eye);
                GD.Print($"FARBLOOM {r} {tag}: eye {eye.DistanceTo(mid):F0} m off, daylight {sky.Daylight:F2}, {lamps.Count(l => l.IsVisibleInTree() && l.GlobalPosition.DistanceTo(eye) < FarLights.FadeBegin + FarLights.FadeLength)} real lights within their fade");
                // The HDR value at each lamp: linear tonemap at 1/32 exposure, no glow, no grading (sRGB back to linear, times 32).
                (bool glow, float exposure, bool adjust, var tonemap) = (env.GlowEnabled, env.TonemapExposure, env.AdjustmentEnabled, env.TonemapMode);
                (env.GlowEnabled, env.TonemapExposure, env.AdjustmentEnabled, env.TonemapMode) = (false, 1f / 32f, false, Godot.Environment.ToneMapper.Linear);
                foreach (int x in Drawn(3)) yield return x;
                var hdr = Peaks(Read(), points, 3).Select(v => v * 32f).OrderByDescending(v => v).ToList();
                (env.GlowEnabled, env.TonemapExposure, env.AdjustmentEnabled, env.TonemapMode) = (glow, exposure, adjust, tonemap);
                GD.Print(hdr.Count == 0 ? $"FARBLOOM {r} {tag}: no lamp on screen"
                    : string.Create(CultureInfo.InvariantCulture, $"FARBLOOM {r} {tag} hdr: brightest {hdr[0]:F2}, median {hdr[hdr.Count / 2]:F2}, over 2.0: {hdr.Count(v => v > 2f)} of {hdr.Count}"));
                // The bright pixels round the lamps with each part out in turn.
                foreach (string part in new[] { "all", "-glow", "-far points", "-real lights", "-lit faces", "aa off", "all again" })
                {
                    env.GlowEnabled = part != "-glow";
                    far.Visible = part != "-far points";
                    foreach (Light3D l in lamps) l.Visible = part != "-real lights";
                    foreach (MeshInstance3D f in faces) f.Visible = part != "-lit faces";
                    Game.Game.SetAntiAliasing(_game.GetViewport(), part == "aa off" ? Game.AntiAliasing.Off : _game.Settings.Aa);
                    foreach (int x in Drawn(3)) yield return x;
                    var (white, bright, sum, shown) = Blobs(Read(), points, 24);
                    GD.Print(string.Create(CultureInfo.InvariantCulture, $"FARBLOOM {r} {tag} {part}: {shown} lamps on screen, white px {white}, bright px {bright}, light {sum:F0}"));
                }
                if (t == night) continue;
                foreach (int x in Snap($"lamps-{tag}")) yield return x;
                // The pan: 24 degrees across the place in 2 s, 30 frames a second, every frame saved.
                string pan = Path.Combine(dir, $"pan-{tag}-{r}");
                Directory.CreateDirectory(pan);
                Vector3 flat = (look - eye) with { Y = 0f };
                float yaw = MathF.Atan2(flat.X, flat.Z), dist = flat.Length();
                var light = new Dictionary<int, List<float>>();
                var whites = new List<int>();
                for (int f = 0; f < 60; f++)
                {
                    float a = yaw + Mathf.DegToRad(-12f + 24f * f / 59f);
                    Look(eye, eye + new Vector3(MathF.Sin(a), 0f, MathF.Cos(a)) * dist + Vector3.Up * (look.Y - eye.Y));
                    foreach (int x in Drawn(1)) yield return x;
                    foreach (int x in Drawn(1)) yield return x;
                    Image img = Read();
                    img.SavePng(Path.Combine(pan, $"f{f:00}.png"));
                    var each = Each(img, points, 16);
                    whites.Add(each.Sum(e => e.White));
                    foreach (var (i, sum, _) in each) (light.TryGetValue(i, out var s) ? s : light[i] = new List<float>()).Add(sum);
                }
                // Flicker: a lamp's light from one frame to the next, against its mean (a lamp steady in the frame scores 0).
                var flick = light.Values.Where(s => s.Count > 10 && s.Average() > 1f).Select(s => s.Zip(s.Skip(1), (p, q) => MathF.Abs(q - p)).Average() / s.Average()).OrderBy(v => v).ToList();
                GD.Print(flick.Count == 0 ? $"FARBLOOM {r} {tag} pan: no lamp in view"
                    : string.Create(CultureInfo.InvariantCulture, $"FARBLOOM {r} {tag} pan: {flick.Count} lamps traced, flicker median {flick[flick.Count / 2]:P1}, worst {flick[^1]:P1}; white px a frame {whites.Average():F1} (low {whites.Min()}, high {whites.Max()})"));
            }
        }

        // The town's biggest lived-in place close up, by day and at dusk.
        PoiSite place = far.Of.Where(o => o.Value.Lived && o.Value.Count > 0).OrderBy(o => Middle(o.Key).DistanceTo(mid)).ThenByDescending(o => o.Value.Count).Select(o => o.Key).FirstOrDefault();
        if (place != null)
        {
            Vector3 at = Middle(place);
            GD.Print($"FARBLOOM {r}: close up {place.Name} ({place.State}, {far.Of[place].Count} far points)");
            foreach (double t in new[] { noon, dusk })
            {
                foreach (int x in At(Clear(at, 60f, 8f), at + Vector3.Up * 3f, t, 300)) yield return x;
                foreach (int x in Snap($"place-close-{When(t)}")) yield return x;
            }
        }

        // A shore, where there is one within 4 km: the water by day.
        Vector3? sea = null;
        for (float off = 200f; off < 4000f && sea == null; off += 100f)
            for (int k = 0; k < 36 && sea == null; k++)
            {
                Vector3 p = Ahead(start, k * MathF.Tau / 36f, off);
                if (world.Map.IsSea(Mathx.WrapX(p.X, world.Width), Mathx.Wrap(p.Z, world.Height))) sea = p;
            }
        if (sea is { } water)
        {
            Vector3 land = water + ((start - water) with { Y = 0f }).Normalized() * 60f;
            foreach (int x in At(Ground(land) + Vector3.Up * 6f, water with { Y = 0f }, noon, 300)) yield return x;
            foreach (int x in Snap("shore-day")) yield return x;
        }
        else GD.Print("FARBLOOM: no sea within 4 km");
        // Last (it stays): a dust storm 250 m off the start, our own volume shader.
        Vector3 toward = new Vector3(MathF.Sin(0.6f), 0f, MathF.Cos(0.6f));
        DustStorm storm = sim.AddDustStorm(Ahead(start, 0.6f, 400f), 1f, Vector2.Zero);
        storm.Position = new Vector3(start.X, 0f, start.Z) + toward * (250f + storm.HalfLength);
        foreach (int x in At(meadow, Ground(Ahead(start, 0.6f, 200f)) + Vector3.Up * 20f, noon, 240)) yield return x;
        foreach (int x in Snap("duststorm-day")) yield return x;
        RenderingServer.FramePostDraw -= count;
    }

    Image Read()
    {
        Image img = _game.GetViewport().GetTexture().GetImage();
        img.Convert(Image.Format.Rgb8);
        return img;
    }

    /// <summary>Each point's place on the image, where it is in front of the camera and on it.</summary>
    List<(int I, int X, int Y)> Screen(Image img, List<Vector3> points)
    {
        Camera3D cam = _game.Camera;
        float scale = img.GetWidth() / cam.GetViewport().GetVisibleRect().Size.X;
        var on = new List<(int, int, int)>();
        for (int i = 0; i < points.Count; i++)
        {
            if (cam.IsPositionBehind(points[i])) continue;
            Vector2 s = cam.UnprojectPosition(points[i]) * scale;
            if (s.X >= 0 && s.Y >= 0 && s.X < img.GetWidth() && s.Y < img.GetHeight()) on.Add((i, (int)s.X, (int)s.Y));
        }
        return on;
    }

    static float Linear(byte b) { float c = b / 255f; return c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f); }

    /// <summary>The brightest channel, linear, within <paramref name="box"/> pixels of each point on screen.</summary>
    List<float> Peaks(Image img, List<Vector3> points, int box)
    {
        byte[] d = img.GetData();
        int w = img.GetWidth(), h = img.GetHeight();
        var peaks = new List<float>();
        foreach (var (_, px, py) in Screen(img, points))
        {
            byte most = 0;
            for (int y = Math.Max(0, py - box); y <= Math.Min(h - 1, py + box); y++)
            for (int x = Math.Max(0, px - box); x <= Math.Min(w - 1, px + box); x++)
                for (int c = 0; c < 3; c++) most = Math.Max(most, d[(y * w + x) * 3 + c]);
            peaks.Add(Linear(most));
        }
        return peaks;
    }

    /// <summary>Within <paramref name="box"/> pixels of any point on screen: white pixels (every channel past 0.95), bright ones (luminance past 0.5), their summed luminance, and the points shown.</summary>
    (int White, int Bright, float Sum, int Shown) Blobs(Image img, List<Vector3> points, int box)
    {
        byte[] d = img.GetData();
        int w = img.GetWidth(), h = img.GetHeight();
        var seen = new HashSet<int>();
        var on = Screen(img, points);
        int white = 0, bright = 0;
        float sum = 0f;
        foreach (var (_, px, py) in on)
            for (int y = Math.Max(0, py - box); y <= Math.Min(h - 1, py + box); y++)
            for (int x = Math.Max(0, px - box); x <= Math.Min(w - 1, px + box); x++)
            {
                if (!seen.Add(y * w + x)) continue;
                int o = (y * w + x) * 3;
                float lum = 0.2126f * d[o] / 255f + 0.7152f * d[o + 1] / 255f + 0.0722f * d[o + 2] / 255f;
                if (d[o] > 242 && d[o + 1] > 242 && d[o + 2] > 242) white++;
                if (lum > 0.5f) bright++;
                sum += lum;
            }
        return (white, bright, sum, on.Count);
    }

    /// <summary>Each point on screen alone: the luminance summed within <paramref name="box"/> pixels of it, and its white pixels.</summary>
    List<(int I, float Sum, int White)> Each(Image img, List<Vector3> points, int box)
    {
        byte[] d = img.GetData();
        int w = img.GetWidth(), h = img.GetHeight();
        var each = new List<(int, float, int)>();
        foreach (var (i, px, py) in Screen(img, points))
        {
            float sum = 0f;
            int white = 0;
            for (int y = Math.Max(0, py - box); y <= Math.Min(h - 1, py + box); y++)
            for (int x = Math.Max(0, px - box); x <= Math.Min(w - 1, px + box); x++)
            {
                int o = (y * w + x) * 3;
                sum += 0.2126f * d[o] / 255f + 0.7152f * d[o + 1] / 255f + 0.0722f * d[o + 2] / 255f;
                if (d[o] > 242 && d[o + 1] > 242 && d[o + 2] > 242) white++;
            }
            each.Add((i, sum, white));
        }
        return each;
    }
}
