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
/// - lit places in clear sight at about 200 m, 500 m and 1 km or more (the eye chosen from the world's places), by day and at dusk:
///   the HDR value the lamps reach (read at 1/32 exposure, glow off), the bright pixels round them with each part taken out in turn
///   (glow, the far points, the real lamps, the lit faces, anti-aliasing), what makes the white by kind of drawing (Culprits), and a
///   2 s pan across the places, 60 frames, with the frame's white pixels and each lamp's light traced frame by frame;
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
        GD.Print($"FARBLOOM {r}: {DisplayServer.WindowGetSize()} window, aa {_game.Settings.Aa}, tonemap {env.TonemapMode}, glow threshold {env.GlowHdrThreshold} cap {env.GlowHdrLuminanceCap} bloom {env.GlowBloom}");
        // The hour, where the eye stands (a small world's day moves on by kilometres): the sun highest, 3 degrees under the
        // horizon in the evening, lowest, or 15 degrees up in the morning.
        // Read off the sky itself (its sun as tracked), the hour left as it was.
        double TimeFor(string when)
        {
            double was = sky.TimeOfDay;
            var up = new float[1000];
            for (int k = 0; k < up.Length; k++)
            {
                sky.TimeOfDay = k / 1000.0;
                sky.Track();
                up[k] = sky.ToSun.Y;
            }
            sky.TimeOfDay = was;
            int noon = Array.IndexOf(up, up.Max());
            if (when == "day") return noon / 1000.0;
            if (when == "night") return Array.IndexOf(up, up.Min()) / 1000.0;
            int way = when == "dusk" ? 1 : -1;
            float under = MathF.Sin(Mathf.DegToRad(when == "dusk" ? -3f : 15f));
            for (int k = 1; k < 500; k++)
                if (up[(noon + way * k + 1000) % 1000] < under) return (noon + way * k + 1000) % 1000 / 1000.0;
            return noon / 1000.0;
        }

        // Each frame drawn after the camera moved there (the read-back is the last frame drawn).
        IEnumerable<int> Drawn(int frames = 2)
        {
            int was = drawn;
            for (int i = 0; i < 600 && drawn < was + frames; i++) yield return 0;
        }
        IEnumerable<int> At(Vector3 eye, Vector3 look, string when, int settle = 150)
        {
            Vector3 back = (eye - look) with { Y = 0f };
            _game.Survivor.PlaceOutside(((eye with { Y = _game.Zone.GroundAt(eye.X, eye.Z).Y + 0.3f }) + back.Normalized() * 3f).ToNumerics());
            for (int i = 0; i < settle || !_game.Zone.Streamer.Settled && i < 1800; i++)
            {
                if (i % 60 == 2) sky.TimeOfDay = TimeFor(when);
                Look(eye, look);
                yield return 0;
            }
        }
        IEnumerable<int> Snap(string name)
        {
            foreach (int x in Shot(Path.Combine(dir, $"{name}-{r}.png"))) yield return x;
        }

        // ---- The look on both renderers ----
        Vector3 Ahead(Vector3 from, float bearing, float off) => from + new Vector3(MathF.Sin(bearing), 0f, MathF.Cos(bearing)) * off;
        Vector3 Ground(Vector3 p) => p with { Y = _game.Zone.GroundAt(p.X, p.Z).Y };
        Vector3 meadow = start + Vector3.Up * 1.7f;
        foreach (int x in At(meadow, Ground(Ahead(start, 0.6f, 80f)) + Vector3.Up * 1f, "day")) yield return x;
        foreach (int x in Snap("meadow-day")) yield return x;
        // The sun's sky, the sun 15 degrees up (its disc is meant to be the brightest thing in sight).
        sky.TimeOfDay = TimeFor("morning");
        sky.Track();
        Vector3 sun = sky.ToSun;
        foreach (int x in At(meadow, meadow + (sun with { Y = sun.Y * 0.6f }) * 100f, "morning")) yield return x;
        foreach (int x in Snap("sun-15deg")) yield return x;
        sim.Snap(WeatherKind.Fog);
        foreach (int x in At(meadow, Ground(Ahead(start, 0.6f, 80f)) + Vector3.Up * 1f, "day", 300)) yield return x;
        foreach (int x in Snap("fog-day")) yield return x;
        sim.Snap(WeatherKind.Clear);

        // A ship set down near the start, close up, by day and at dusk (its lamps lit).
        Vector3 pad = Play.FlatSpot(start, 40f, 0.6f, 0.4f, span: 14f);
        Playthrough.Clearing(_game.Zone, pad, 30f);
        Vessel ship = Vessel.Spawn(_game.Zone, CoreCraft.Skiff(_game.Zone.Data), (pad + Vector3.Up * 3f).ToNumerics(), 0f, landed: true);
        ship.Settle();
        Vector3 shipAt = ship.Body.Position.ToGodot();
        foreach (string t in new[] { "day", "dusk" })
        {
            foreach (int x in At(shipAt + new Vector3(7f, 3f, 7f), shipAt, t)) yield return x;
            foreach (int x in Snap($"ship-{t}")) yield return x;
        }

        // ---- The lamps: lit places in sight at about 200 m, 500 m and 1 km or more (owner, 30 Nov: the blobs stood where distant places are) ----
        Vector3 Near(double x, double z) => world.NearestCopy(new Vector3((float)x, 0f, (float)z), start) with { Y = world.GroundHeight(Mathx.WrapX(x, world.Width), Mathx.Wrap(z, world.Height)) };
        Vector3 Middle(PoiSite s) => Near((s.Footprint.Min.X + s.Footprint.Max.X + 1) * 0.5, (s.Footprint.Min.Z + s.Footprint.Max.Z + 1) * 0.5);
        float GroundOf(Vector3 p) => world.GroundHeight(Mathx.WrapX(p.X, world.Width), Mathx.Wrap(p.Z, world.Height));
        // A clear line over the ground from the eye to a place, 10 m over its middle.
        bool Seen(Vector3 eye, Vector3 at)
        {
            for (float t = 0.03f; t < 0.95f; t += 0.01f)
            {
                Vector3 q = eye.Lerp(at + Vector3.Up * 10f, t);
                if (GroundOf(q) > q.Y - 2f) return false;
            }
            return true;
        }
        var lit = world.Pois.Where(q => FarLights.Lived(q) && FarLights.Lamps(q) > 0).Select(q => (Site: q, At: Middle(q))).Where(q => q.At.DistanceTo(start) < 9000f).ToList();
        var every = world.Pois.Select(Middle).ToList();
        // The eyes to try: 200 m off a lit place, 25 m over open ground (clear of every place), facing it, with lit places in a
        // 60 degree cone at 350 to 750 m and at 900 m or more, the ground clear between; the most such places, on the highest ground, first.
        var tries = new List<(float Score, Vector3 Eye, (PoiSite Site, Vector3 At) Near, List<(PoiSite Site, Vector3 At)> InView)>();
        foreach (var a in lit.OrderBy(q => q.At.DistanceTo(start)).Take(40))
            for (int k = 0; k < 24; k++)
            {
                var way = new Vector3(MathF.Sin(k * MathF.Tau / 24f), 0f, MathF.Cos(k * MathF.Tau / 24f));
                Vector3 eye = a.At + way * 200f;
                if (every.Any(m => (m - eye with { Y = m.Y }).Length() < 70f)) continue;
                eye.Y = GroundOf(eye) + 25f;
                if (!Seen(eye, a.At)) continue;
                var inView = lit.Where(q =>
                {
                    Vector3 d = (q.At - eye) with { Y = 0f };
                    float off = d.Length();
                    return off > 120f && off < 3500f && (-way).Dot(d / off) > 0.866f && Seen(eye, q.At);
                }).ToList();
                bool mid = inView.Any(q => q.At.DistanceTo(eye) is > 350f and < 750f), farther = inView.Any(q => q.At.DistanceTo(eye) > 900f);
                tries.Add(((mid ? 1000f : 0f) + (farther ? 1000f : 0f) + inView.Count * 10f + (eye.Y - a.At.Y), eye, a, inView));
            }
        tries = tries.OrderByDescending(c => c.Score).GroupBy(c => c.Near.Site).SelectMany(g => g.Take(2)).Take(8).ToList();
        if (tries.Count == 0)
        {
            GD.Print("FARBLOOM: no lit place in clear sight anywhere near on this world");
            RenderingServer.FramePostDraw -= count;
            yield break;
        }
        // Each tried at dusk, its places built: the lamps really seen (a far point lifting its pixels, drawn against hidden) near,
        // at 350 to 750 m and at 900 m or more. The eye that sees lamps in the most of those bands, and the most lamps, is the one.
        // --try=N takes the Nth (as numbered there) without trying: the other side of an A/B stands where the first one did.
        (float Score, Vector3 Eye, (PoiSite Site, Vector3 At) Near, List<(PoiSite Site, Vector3 At)> InView) best = default;
        float bestSeen = -1f;
        string bestSays = "";
        if (_args.TryGetValue("try", out string pick)) (best, bestSays) = (tries[int.Parse(pick)], $"try {pick}, given");
        else foreach (var c in tries)
        {
            Vector3 look = c.Near.At + Vector3.Up * 4f;
            foreach (int x in At(c.Eye, look, "dusk")) yield return x;
            for (int i = 0; i < 900 && c.InView.Any(q => !far.Of.ContainsKey(q.Site)); i++) { Look(c.Eye, look); yield return 0; }
            far.Visible = true;
            foreach (int x in Drawn(3)) yield return x;
            Image on = Read();
            far.Visible = false;
            foreach (int x in Drawn(3)) yield return x;
            Image off = Read();
            far.Visible = true;
            var bands = new int[3];
            foreach (var q in c.InView)
            {
                if (!far.Of.TryGetValue(q.Site, out var o)) continue;
                var pts = Enumerable.Range(o.First, o.Count).Select(i => PointAt(far, i, c.Eye)).ToList();
                int seen = Lifted(on, off, pts, 0.04f);
                float d = q.At.DistanceTo(c.Eye);
                bands[d < 350f ? 0 : d < 900f ? 1 : 2] += seen;
            }
            float score = bands.Count(b => b > 0) * 1000f + bands.Sum();
            string says = $"lamps seen near {bands[0]}, 350 to 900 m {bands[1]}, past 900 m {bands[2]}";
            GD.Print($"FARBLOOM {r}: tried the eye by {c.Near.Site.Name}: {says}");
            if (score > bestSeen) (best, bestSeen, bestSays) = (c, score, says);
        }
        Vector3 lampEye = best.Eye, lampLook = best.Near.At + Vector3.Up * 4f;
        GD.Print($"FARBLOOM {r}: the eye (try {tries.IndexOf(best)}) at {lampEye:F0}, {lampEye.Y - best.Near.At.Y:F0} m over the near place ({bestSays}); in sight: "
            + string.Join("; ", best.InView.OrderBy(q => q.At.DistanceTo(lampEye)).Select(q => $"{q.Site.Name} ({q.Site.State}, {q.Site.Occupancy?.Main.ToString() ?? "nobody"}) {q.At.DistanceTo(lampEye):F0} m, {FarLights.Lamps(q.Site):F0} lamps")));
        foreach (int x in At(lampEye, lampLook, "dusk")) yield return x;
        // Every far point counts (those off screen or out are left out where they are measured).
        List<Vector3> Points(Vector3 eye) => Enumerable.Range(0, far.PointCount).Select(i => PointAt(far, i, eye)).ToList();
        var lamps = new List<Light3D>();
        foreach (Node n in _game.Zone.Pois.FindChildren("*", "Light3D", true, false)) if (n is Light3D l) lamps.Add(l);
        var faces = _game.Zone.Pois.FindChildren("Lit", "MeshInstance3D", true, false).Cast<MeshInstance3D>().ToList();
        GD.Print($"FARBLOOM {r}: {lamps.Count} real lights under the places ({lamps.Count(l => l.DistanceFadeEnabled)} fade from {FarLights.FadeBegin} m), {faces.Count} lit faces, {far.PointCount} far points");

        foreach (string t in new[] { "day", "dusk" })
        {
            string tag = $"lamps-{t}";
            foreach (int x in At(lampEye, lampLook, t, 300)) yield return x;
            var points = Points(lampEye);
            GD.Print($"FARBLOOM {r} {tag}: daylight {sky.Daylight:F2}, {lamps.Count(l => l.IsVisibleInTree() && l.GlobalPosition.DistanceTo(lampEye) < FarLights.FadeBegin + FarLights.FadeLength)} real lights within their fade");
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
            foreach (int x in Culprits(tag)) yield return x;
            foreach (int x in Snap(tag)) yield return x;
            // The pan: 50 degrees across the places in sight in 2 s, 30 frames a second, every frame saved.
            string pan = Path.Combine(dir, $"pan-{t}-{r}");
            Directory.CreateDirectory(pan);
            Vector3 flat = (lampLook - lampEye) with { Y = 0f };
            float yaw = MathF.Atan2(flat.X, flat.Z), dist = flat.Length();
            var light = new Dictionary<int, List<float>>();
            var whites = new List<int>();
            for (int f = 0; f < 60; f++)
            {
                float a = yaw + Mathf.DegToRad(-25f + 50f * f / 59f);
                Look(lampEye, lampEye + new Vector3(MathF.Sin(a), 0f, MathF.Cos(a)) * dist + Vector3.Up * (lampLook.Y - lampEye.Y));
                foreach (int x in Drawn(1)) yield return x;
                foreach (int x in Drawn(1)) yield return x;
                Image img = Read();
                img.SavePng(Path.Combine(pan, $"f{f:00}.png"));
                whites.Add(Count(img, (r8, g8, b8) => r8 > 242 && g8 > 242 && b8 > 242));
                foreach (var (i, sum, _) in Each(img, points, 16)) (light.TryGetValue(i, out var q) ? q : light[i] = new List<float>()).Add(sum);
            }
            // Flicker: a lamp's light from one frame to the next, against its mean (a lamp steady in the frame scores 0).
            var flick = light.Values.Where(q => q.Count > 10 && q.Average() > 1f).Select(q => q.Zip(q.Skip(1), (u, v) => MathF.Abs(v - u)).Average() / q.Average()).OrderBy(v => v).ToList();
            string traced = flick.Count == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $"; {flick.Count} lamps traced, flicker median {flick[flick.Count / 2]:P1}, worst {flick[^1]:P1}");
            GD.Print(string.Create(CultureInfo.InvariantCulture, $"FARBLOOM {r} {tag} pan: white px a frame (whole frame) {whites.Average():F1} (low {whites.Min()}, high {whites.Max()}){traced}"));
        }

        // The near place close up, by day and at dusk.
        Vector3 at = best.Near.At;
        GD.Print($"FARBLOOM {r}: close up {best.Near.Site.Name} ({best.Near.Site.State})");
        foreach (string t in new[] { "day", "dusk" })
        {
            foreach (int x in At(Clear(at, 60f, 8f), at + Vector3.Up * 3f, t, 300)) yield return x;
            foreach (int x in Snap($"place-close-{t}")) yield return x;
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
            foreach (int x in At(Ground(land) + Vector3.Up * 6f, water with { Y = 0f }, "day", 300)) yield return x;
            foreach (int x in Snap("shore-day")) yield return x;
        }
        else GD.Print("FARBLOOM: no sea within 4 km");
        // Last (it stays): a dust storm 250 m off the start, our own volume shader.
        Vector3 toward = new Vector3(MathF.Sin(0.6f), 0f, MathF.Cos(0.6f));
        DustStorm storm = sim.AddDustStorm(Ahead(start, 0.6f, 400f), 1f, Vector2.Zero);
        storm.Position = new Vector3(start.X, 0f, start.Z) + toward * (250f + storm.HalfLength);
        foreach (int x in At(meadow, Ground(Ahead(start, 0.6f, 200f)) + Vector3.Up * 20f, "day", 240)) yield return x;
        foreach (int x in Snap("duststorm-day")) yield return x;
        RenderingServer.FramePostDraw -= count;
    }

    /// <summary>
    /// What makes the white in this frame: the white pixels as drawn, the pixels past 4,000 (linear, no glow, 1/4096 exposure)
    /// and the pure black ones (linear, no glow: a value that is no number); then the same with each kind of drawing hidden
    /// in turn (by its shader and the part of the game it is under), and with anti-aliasing off.
    /// </summary>
    IEnumerable<int> Culprits(string tag)
    {
        var env = _game.Zone.Sky.Environment;
        (int White, int Huge, int Black) got = default;
        IEnumerable<int> Frames()
        {
            int was = Engine.GetFramesDrawn();
            for (int i = 0; i < 600 && Engine.GetFramesDrawn() < was + 3; i++) yield return 0;
        }
        IEnumerable<int> Bogus()
        {
            foreach (int x in Frames()) yield return x;
            int white = Count(Read(), (r, g, b) => r > 242 && g > 242 && b > 242);
            (bool glow, float exposure, bool adjust, var tonemap) = (env.GlowEnabled, env.TonemapExposure, env.AdjustmentEnabled, env.TonemapMode);
            (env.GlowEnabled, env.AdjustmentEnabled, env.TonemapMode, env.TonemapExposure) = (false, false, Godot.Environment.ToneMapper.Linear, 1f / 4096f);
            foreach (int x in Frames()) yield return x;
            int huge = Count(Read(), (r, g, b) => Math.Max(r, Math.Max(g, b)) >= 250);
            env.TonemapExposure = 1f;
            foreach (int x in Frames()) yield return x;
            int black = Count(Read(), (r, g, b) => r == 0 && g == 0 && b == 0);
            (env.GlowEnabled, env.TonemapExposure, env.AdjustmentEnabled, env.TonemapMode) = (glow, exposure, adjust, tonemap);
            got = (white, huge, black);
        }
        var kinds = new Dictionary<string, List<GeometryInstance3D>>();
        foreach (Node n in _game.FindChildren("*", "GeometryInstance3D", true, false))
            if (n is GeometryInstance3D g && g.IsVisibleInTree()) (kinds.TryGetValue(KindOf(g), out var l) ? l : kinds[KindOf(g)] = new()).Add(g);
        foreach (int x in Bogus()) yield return x;
        var all = got;
        GD.Print($"FARBLOOM {tag} culprits: all: white {all.White}, past 4,000 {all.Huge}, black {all.Black} ({kinds.Count} kinds of drawing)");
        Game.Game.SetAntiAliasing(_game.GetViewport(), Game.AntiAliasing.Off);
        foreach (int x in Bogus()) yield return x;
        GD.Print($"FARBLOOM {tag} culprits: aa off: white {got.White}, past 4,000 {got.Huge}, black {got.Black}");
        Game.Game.SetAntiAliasing(_game.GetViewport(), _game.Settings.Aa);
        foreach (var (kind, list) in kinds.OrderByDescending(k => k.Value.Count))
        {
            foreach (GeometryInstance3D g in list) if (GodotObject.IsInstanceValid(g)) g.Visible = false;
            foreach (int x in Bogus()) yield return x;
            foreach (GeometryInstance3D g in list) if (GodotObject.IsInstanceValid(g)) g.Visible = true;
            if (got != all) GD.Print($"FARBLOOM {tag} culprits: -{kind} ({list.Count}): white {got.White}, past 4,000 {got.Huge}, black {got.Black}");
        }
    }

    /// <summary>A drawing's kind: the part of the game it is under, its node type and its shader.</summary>
    string KindOf(GeometryInstance3D g)
    {
        Material m = g.MaterialOverride ?? (g is MeshInstance3D mi && mi.Mesh?.GetSurfaceCount() > 0 ? mi.GetActiveMaterial(0)
            : g is MultiMeshInstance3D mm ? mm.Multimesh?.Mesh?.SurfaceGetMaterial(0) : null);
        string shader = m is ShaderMaterial sm ? sm.Shader?.ResourcePath is { Length: > 0 } path ? path.GetFile() : $"inline shader {sm.Shader?.Code?.Length}" : m?.GetType().Name ?? "no material";
        Node a = g;
        while (a.GetParent() is { } up && up != _game.Zone && up != _game && up.GetParent() != null) a = up;
        return $"{a.Name}/{g.GetType().Name}/{shader}";
    }

    static int Count(Image img, Func<byte, byte, byte, bool> pick)
    {
        byte[] d = img.GetData();
        int n = 0;
        for (int o = 0; o + 2 < d.Length; o += 3) if (pick(d[o], d[o + 1], d[o + 2])) n++;
        return n;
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

    /// <summary>The points on screen whose layer lifts the brightest pixel within 3 of them by more than <paramref name="least"/> (luminance), drawn against hidden.</summary>
    int Lifted(Image on, Image off, List<Vector3> points, float least)
    {
        byte[] a = on.GetData(), b = off.GetData();
        int w = on.GetWidth(), h = on.GetHeight(), n = 0;
        static float Lum(byte[] d, int o) => (0.2126f * d[o] + 0.7152f * d[o + 1] + 0.0722f * d[o + 2]) / 255f;
        foreach (var (_, px, py) in Screen(on, points))
        {
            float most = 0f;
            for (int y = Math.Max(0, py - 3); y <= Math.Min(h - 1, py + 3); y++)
            for (int x = Math.Max(0, px - 3); x <= Math.Min(w - 1, px + 3); x++)
                most = MathF.Max(most, Lum(a, (y * w + x) * 3) - Lum(b, (y * w + x) * 3));
            if (most > least) n++;
        }
        return n;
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
