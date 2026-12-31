using GalHack.Physics.Engine;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Slice.Surface;
using WeatherKind = Weather.Model.WeatherKind;
using TInt3 = TerrainDigging.Terrain.Int3;

namespace Slice.Tests;

/// <summary>The coarse map of the land past the sky light's field, read as the shader reads it (<see cref="SkyLit"/>): how open to the sky a spot is by it.</summary>
sealed class FarMap
{
    public readonly Vector4 Rect;
    readonly float[] _map;
    readonly int _side;

    static object Of(SkyLight light, string name) => typeof(SkyLight).GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(light);
    public static bool Waits(SkyLight light) => Of(light, "_groundJob") != null;

    public FarMap(SkyLight light)
    {
        Rect = (Vector4)Of(light, "_groundRect");
        var image = (Image)Of(light, "_groundImage");
        _side = image.GetWidth();
        _map = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(image.GetData()).ToArray();
    }

    public float Open(Vector3 p)
    {
        float cell = Rect.Z / _side, fx = (p.X - Rect.X) / cell - 0.5f, fz = (p.Z - Rect.Y) / cell - 0.5f;
        int ix = Mathf.FloorToInt(fx), iz = Mathf.FloorToInt(fz);
        float M(int i, int k) => _map[Math.Clamp(k, 0, _side - 1) * _side + Math.Clamp(i, 0, _side - 1)];
        float h = Mathf.Lerp(Mathf.Lerp(M(ix, iz), M(ix + 1, iz), fx - ix), Mathf.Lerp(M(ix, iz + 1), M(ix + 1, iz + 1), fx - ix), fz - iz);
        return Mathf.SmoothStep(h - 10f, h - 4f, p.Y);
    }
}

public sealed partial class Staging
{
    /// <summary>
    /// The land's own dark from far off (--view=cliffdark --out=DIR): the foot of the sheerest cliff near (or --spot=x,z), a tunnel dug into it and the nearest
    /// cave's mouth, each from past where the light's field ends to well inside it. Before and after a change to the far map, on the same seed.
    /// </summary>
    IEnumerable<int> CliffDark()
    {
        var zone = _game.Zone;
        string dir = _args.GetValueOrDefault("out", "cliffdark");
        System.IO.Directory.CreateDirectory(dir);
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.ClockScale = 0;
        float High(float x, float z) => zone.Grounds.Natural(x, z);
        Vector3 from = _game.Survivor.WorldFeet;
        // The foot: low ground with the most land over it eight metres off.
        (float Rise, Vector3 Foot, Vector3 Into) cliff = default;
        void Try(float x, float z)
        {
            float foot = High(x, z);
            for (int k = 0; k < 16; k++)
            {
                var way = new Vector3(MathF.Cos(k * MathF.Tau / 16f), 0f, MathF.Sin(k * MathF.Tau / 16f));
                float rise = High(x + way.X * 8f, z + way.Z * 8f) - foot;
                // (Open ground before it, to look over.)
                if (rise > cliff.Rise && MathF.Abs(High(x - way.X * 20f, z - way.Z * 20f) - foot) < 8f && MathF.Abs(High(x - way.X * 70f, z - way.Z * 70f) - foot) < 20f) cliff = (rise, new Vector3(x, foot, z), way);
            }
        }
        if (_args.TryGetValue("spot", out string spot))
        {
            float[] at = spot.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            for (int x = -12; x <= 12; x += 2) for (int z = -12; z <= 12; z += 2) Try(at[0] + x, at[1] + z);
        }
        else
            for (int x = -1200; x <= 1200; x += 12) { for (int z = -1200; z <= 1200; z += 12) Try(from.X + x, from.Z + z); if (x % 120 == 0) yield return 0; }
        GD.Print($"CLIFF {_game.World}: {cliff.Rise:F0} m up in 8 from {cliff.Foot}, into it {cliff.Into}");

        IEnumerable<int> Look(string name, Vector3 at, Vector3 outward)
        {
            foreach (float off in new[] { 100f, 85f, 75f, 68f, 60f, 45f, 25f })
            {
                Vector3 eye = at + outward * off;
                eye.Y = MathF.Max(High(eye.X, eye.Z) + 2f, at.Y + 1.5f + off * 0.12f);
                _game.Survivor.PlaceOutside(new Vector3(eye.X, High(eye.X, eye.Z) + 0.2f, eye.Z).ToNumerics());
                _game.FixedCamera = new Transform3D(Basis.LookingAt(at + Vector3.Up * 1.5f - eye, Vector3.Up), eye);
                foreach (int x in _drive.UntilSettled()) yield return x;
                Harness.TimeOfDay(zone, HighSun(_game));
                foreach (int x in _drive.Wait(90)) yield return x;
                Image image = _game.GetViewport().GetTexture().GetImage();
                int w = image.GetWidth(), h = image.GetHeight();
                // The same twelve metres of land at every distance.
                int half = Math.Clamp((int)(12f / off * h / 2f / MathF.Tan(Mathf.DegToRad(_game.Camera.Fov / 2f))), 40, h / 2);
                Image part = image.GetRegion(new Rect2I(w / 2 - half, h / 2 - half, half * 2, half * 2));
                part.Resize(400, 400, Image.Interpolation.Bilinear);
                int black = 0;
                for (int y = 0; y < 400; y += 4) for (int x = 0; x < 400; x += 4) if (part.GetPixel(x, y).Luminance < 0.03f) black++;
                GD.Print($"CLIFF {name} from {off:F0} m: {part.SavePng($"{dir}/{name}-{off:F0}.png")}, {black / 100f:F1} % black");
            }
        }
        string only = _args.GetValueOrDefault("only", "black,foot,tunnel,cave");
        if (only.Contains("black")) foreach (int x in Black()) yield return x;
        // (From aside, as the smudge stands against the wall.)
        Vector3 outward = (-cliff.Into).Rotated(Vector3.Up, 0.6f);
        if (cliff.Rise > 8f && (only.Contains("foot") || only.Contains("tunnel")))
        {
            if (only.Contains("foot")) foreach (int x in Look("foot", cliff.Foot, outward)) yield return x;
            // A tunnel 32 m in, two metres over the foot, four wide.
            foreach (int x in StandClose(cliff.Foot)) yield return x;
            for (float d = -2f; d <= 32f; d += 1.5f)
            {
                Vector3 p = cliff.Foot + cliff.Into * d + Vector3.Up * 2f;
                zone.Edits.Dig(new TInt3(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y), Mathf.FloorToInt(p.Z)), 2.2f);
            }
            foreach (int x in _drive.Wait(120)) yield return x;
            foreach (int x in Look("tunnel", cliff.Foot + Vector3.Up, -cliff.Into)) yield return x;
        }
        if (!only.Contains("cave")) { }
        else if (NearestCave(_game) is { } cave)
        {
            Vector3 way = ((cave.Line[0] - cave.Line[^1]) with { Y = 0f }).Normalized();
            GD.Print($"CLIFF a cave's mouth at {cave.Mouth}, {cave.Line.Length} points in");
            foreach (int x in Look("cave", cave.Mouth, way)) yield return x;
        }
        else GD.Print("CLIFF no cave near");
        _game.FixedCamera = null;

        // Open ground that the far map takes for buried, seen from past the field's edge: what the map says hangs on where the sleeper stands, so it's looked for
        // from each stand. --shot=ex,ey,ez,ax,ay,az takes that one again.
        IEnumerable<int> Black()
        {
            if (_args.TryGetValue("shot", out string shot))
            {
                float[] v = shot.Split(',').Select(t => float.Parse(t, CultureInfo.InvariantCulture)).ToArray();
                foreach (int x in From(new Vector3(v[0], v[1], v[2]))) yield return x;
                foreach (int x in Snap(new Vector3(v[0], v[1], v[2]), new Vector3(v[3], v[4], v[5]))) yield return x;
                yield break;
            }
            var feet = new List<(float Rise, Vector3 Foot, Vector3 Into)>();
            for (int x = -1000; x <= 1000; x += 10)
            {
                for (int z = -1000; z <= 1000; z += 10)
                {
                    cliff = default;
                    Try(from.X + x, from.Z + z);
                    if (cliff.Rise > 14f) feet.Add(cliff);
                }
                if (x % 100 == 0) yield return 0;
            }
            GD.Print($"CLIFF {feet.Count} feet of cliffs");
            var seen = new List<Vector3>();
            foreach (var one in feet.OrderByDescending(f => f.Rise))
            {
                if (seen.Any(s => s.DistanceTo(one.Foot) < 80f)) continue;
                if (seen.Count >= 14) break;
                seen.Add(one.Foot);
                Vector3 eye = one.Foot - one.Into * 78f;
                eye.Y = MathF.Max(High(eye.X, eye.Z) + 3f, one.Foot.Y + 14f);
                foreach (int x in From(eye)) yield return x;
                for (int i = 0; i < 600 && FarMap.Waits(zone.Light); i++) yield return 0;
                var far = new FarMap(zone.Light);
                (float Open, Vector3 At) worst = (0.3f, default);
                for (float x = -36f; x <= 36f; x += 1.5f)
                    for (float z = -36f; z <= 36f; z += 1.5f)
                    {
                        var p = new Vector3(one.Foot.X + x, 0f, one.Foot.Z + z);
                        p.Y = High(p.X, p.Z) + 0.5f;
                        if (MathF.Max(MathF.Abs(p.X - eye.X), MathF.Abs(p.Z - eye.Z)) < 68f || far.Open(p) >= worst.Open) continue;
                        // (Nothing of the land between.)
                        if (Enumerable.Range(1, 30).Any(k => eye.Lerp(p, k / 31f) is var q && q.Y < High(q.X, q.Z) - 0.2f)) continue;
                        worst = (far.Open(p), p);
                    }
                GD.Print($"CLIFF {one.Rise:F0} m at {one.Foot}: {(worst.At == default ? "none black in sight" : $"black at {worst.At}")}");
                if (worst.At == default) continue;
                GD.Print(FormattableString.Invariant($"CLIFF --shot={eye.X:F2},{eye.Y:F2},{eye.Z:F2},{worst.At.X:F2},{worst.At.Y:F2},{worst.At.Z:F2}"));
                foreach (int x in Snap(eye, worst.At)) yield return x;
                yield break;
            }
        }

        IEnumerable<int> From(Vector3 eye)
        {
            _game.Survivor.PlaceOutside(new Vector3(eye.X, High(eye.X, eye.Z) + 0.2f, eye.Z).ToNumerics());
            _game.FixedCamera = new Transform3D(Basis.LookingAt(Vector3.Forward, Vector3.Up), eye);
            foreach (int x in _drive.UntilSettled()) yield return x;
        }

        IEnumerable<int> Snap(Vector3 eye, Vector3 at)
        {
            _game.FixedCamera = new Transform3D(Basis.LookingAt(at - eye, Vector3.Up), eye);
            Harness.TimeOfDay(zone, HighSun(_game));
            foreach (int x in _drive.Wait(120)) yield return x;
            Image image = _game.GetViewport().GetTexture().GetImage();
            int w = image.GetWidth(), h = image.GetHeight(), half = h / 5;
            image.SavePng($"{dir}/black-whole.png");
            image.GetRegion(new Rect2I(w / 2 - half, h / 2 - half, half * 2, half * 2)).SavePng($"{dir}/black.png");
        }

        IEnumerable<int> StandClose(Vector3 at)
        {
            Vector3 stand = at - cliff.Into * 8f;
            _game.Survivor.PlaceOutside(new Vector3(stand.X, High(stand.X, stand.Z) + 0.2f, stand.Z).ToNumerics());
            _game.FixedCamera = new Transform3D(Basis.LookingAt(cliff.Into, Vector3.Up), stand + Vector3.Up * 2f);
            foreach (int x in _drive.UntilSettled()) yield return x;
        }
    }
}
