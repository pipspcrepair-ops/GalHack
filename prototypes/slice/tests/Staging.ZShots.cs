using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GalHack.Geometry;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using Slice.Places;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>
/// Proof sequences of z-fighting as the owner saw it (--view=zshots, windowed). Without --at: the start's place, a city
/// lot, the nearest places of other families and a flavour ruin are visited, and at each the drawn faces within 30 m go
/// through <see cref="Coplanar.Find"/>; each fighting pair is sorted into a kind (a floor's finish, a door's inside, a
/// room's dressing, a plate on a wall, a floor at ground level on the terrain, a place's water, its own blocks, rubble in a ruin) and the biggest of each kind is picked,
/// with an eye 3 to 30 m off it at 10 to 20 degrees to its face with nothing between ("ZSHOT kind|at|normal|eye" lines).
/// With --at=those lines joined by ';' (the same seed): those spots from those eyes. Each is filmed for two seconds (60
/// frames) as the camera strafes half a metre, by day: a sheet of six of its frames goes to --dir as TAG-KIND.png, and
/// the share of the subject's pixels that change colour frame to frame is printed ("ZSHOT flicker kind share").
/// </summary>
public sealed partial class Staging
{
    IEnumerable<int> ZShots()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.42));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Visor.Visible = false;
        string dir = _args.GetValueOrDefault("dir", "."), tag = _args.GetValueOrDefault("tag", "zs");
        System.IO.Directory.CreateDirectory(dir);
        var shots = new List<(string Kind, Vector3 At, Vector3 Normal, Vector3 Eye)>();
        if (_args.TryGetValue("at", out string given))
            foreach (string s in given.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] p = s.Split('|');
                shots.Add((p[0], V(p[1]), V(p[2]), V(p[3])));
            }
        else
        {
            var best = new Dictionary<string, (float Area, Vector3 At, Vector3 Normal, Vector3 Eye)>();
            void Look(string stop, bool ruin)
            {
                Vector3 centre = _game.GetViewport().GetCamera3D()?.GlobalPosition ?? _game.Survivor.WorldFeet;
                var scene = new CoplanarScene();
                scene.Gather(_game, centre, centre, 30f);
                foreach (Coplanar.Pair pr in Coplanar.Find(scene.Faces))
                {
                    Coplanar.Face f = scene.Faces[pr.P], g = scene.Faces[pr.Q];
                    string a = scene.Sources[f.Source], b = scene.Sources[g.Source];
                    System.Numerics.Vector3 nn = Coplanar.Front(f);
                    var n = new Vector3(nn.X, nn.Y, nn.Z);
                    string kind = a.Contains("Door/Leaf") || b.Contains("Door/Leaf") ? "door"
                        : a.Contains("Terrain") != b.Contains("Terrain") ? "ground"
                        : a.EndsWith("/Water") || b.EndsWith("/Water") ? "water"
                        : Dressing(a) || Dressing(b) ? "deco"
                        : ruin ? "rubble"
                        : n.Y > 0.9f && a.Contains("/Cube") && b.Contains("/Cube") ? "finish"
                        : MathF.Abs(n.Y) < 0.3f ? "wall"
                        : n.Y > -0.5f && a.Contains("/Cube") && b.Contains("/Cube") ? "blocks"
                        : null;
                    if (kind == null || best.TryGetValue(kind, out var had) && had.Area >= pr.Area) continue;
                    System.Numerics.Vector3 m = (f.A + f.B + f.C) / 3f;
                    Vector3 at = centre + new Vector3(m.X, m.Y, m.Z);
                    if (Eye(at, n) is Vector3 eye) best[kind] = (pr.Area, at, n, eye);
                }
                GD.Print($"ZSHOT looked at {stop}: {string.Join(", ", best.Keys)}");
            }
            PoiSite home = Named();
            if (home != null)
            {
                foreach (int x in GoTo(home, Gate(home) + Vector3.Up * 0.1f)) yield return x;
                foreach (int x in Stood(home)) yield return x;
                Look(home.Family.Id, false);
            }
            var planet = _game.Zone.Planet;
            Vector3 from = _game.Survivor.WorldFeet;
            var stops = new List<PoiSite>();
            if (planet.Infra?.City is { Sites.Count: > 0 } city) stops.Add(city.Sites.OrderBy(s => _game.Zone.Places.DistanceTo(s, from)).First());
            foreach (var g in planet.Pois.Where(s => s.Instance != null && s != home && !stops.Contains(s)).GroupBy(s => s.Family.Id)
                         .Select(g => g.OrderBy(s => _game.Zone.Places.DistanceTo(s, from)).First()).OrderBy(s => _game.Zone.Places.DistanceTo(s, from)).Take((int)Num("families", 5)))
                stops.Add(g);
            foreach (PoiSite site in stops)
            {
                foreach (int x in GoTo(site, Gate(site) + Vector3.Up * 0.1f)) yield return x;
                foreach (int x in Stood(site)) yield return x;
                Look(site.Family.Id, false);
            }
            var ruin = planet.Infra?.Ruins.OrderBy(r => planet.NearestCopy(new Vector3((float)r.Center.X, from.Y, (float)r.Center.Z), from).DistanceTo(from)).FirstOrDefault();
            if (ruin != null)
            {
                Vector3 c = planet.NearestCopy(new Vector3((float)ruin.Center.X, ruin.OriginY + 0.5f, (float)ruin.Center.Z), from);
                _game.Survivor.PlaceOutside(c.ToNumerics());
                foreach (int x in _drive.UntilSettled()) yield return x;
                foreach (int x in _drive.Wait(240)) yield return x;
                foreach (int x in UntilQuiet(false, c, 30f)) yield return x;
                Look("a ruin", true);
            }
            foreach (var (kind, s) in best) shots.Add((kind, s.At, s.Normal, s.Eye));
            GD.Print("ZSHOT at=" + string.Join(";", shots.Select(s => $"{s.Kind}|{W(s.At)}|{W(s.Normal)}|{W(s.Eye)}")));
        }
        foreach (var (kind, at, normal, eye) in shots)
            foreach (int x in Film(kind, at, normal, eye, System.IO.Path.Combine(dir, $"{tag}-{kind}.png"))) yield return x;
    }

    /// <summary>A room's dressing: a deco piece's mesh (an infrastructure mesh is the roads' and pylons').</summary>
    static bool Dressing(string source) => source.EndsWith("/Mesh") && !source.StartsWith("Infra/");

    static string W(Vector3 v) => string.Format(CultureInfo.InvariantCulture, "{0:F3},{1:F3},{2:F3}", v.X, v.Y, v.Z);

    static Vector3 V(string s)
    {
        float[] p = s.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        return new Vector3(p[0], p[1], p[2]);
    }

    /// <summary>Into a place's fullest room once it stands, looking along it, and on until all that is drawn round it has stood up and dressed (the zfight view's stop).</summary>
    IEnumerable<int> Stood(PoiSite site)
    {
        foreach (int x in IntoRoom(site)) yield return x;
        foreach (int x in UntilQuiet(false, Spot(site), 30f)) yield return x;
    }

    /// <summary>An eye 3 to 30 m off a spot at 10 to 20 degrees to its face, with nothing between it and the spot; null if none.</summary>
    Vector3? Eye(Vector3 at, Vector3 normal)
    {
        var space = _game.Zone.GetWorld3D().DirectSpaceState;
        Vector3 side = normal.Cross(MathF.Abs(normal.Y) > 0.9f ? Vector3.Forward : Vector3.Up).Normalized();
        foreach (float d in new[] { 12f, 8f, 20f, 5f, 30f, 3f })
            foreach (float deg in new[] { 15f, 20f, 10f })
                for (int k = 0; k < 8; k++)
                {
                    // Round the face's normal, a step at a time: along the floor, or along the wall either way.
                    Vector3 along = side.Rotated(normal, k * MathF.Tau / 8f).Normalized();
                    if (MathF.Abs(normal.Y) < 0.9f && MathF.Abs(along.Y) > 0.5f) continue; // a wall is seen from a person's height
                    float r = Mathf.DegToRad(deg);
                    Vector3 eye = at + normal * (d * MathF.Sin(r)) + along * (d * MathF.Cos(r));
                    var ray = PhysicsRayQueryParameters3D.Create(eye, at + normal * 0.05f);
                    if (space.IntersectRay(ray).Count == 0) return eye;
                }
        return null;
    }

    /// <summary>Two seconds (60 frames) of a slow strafe on a spot: a sheet of six frames, and the share of the subject's pixels changing colour frame to frame.</summary>
    IEnumerable<int> Film(string kind, Vector3 at, Vector3 normal, Vector3 eye, string file)
    {
        _game.Survivor.PlaceOutside((eye + Vector3.Down * 1.6f + (eye - at).Normalized() * 1.5f).ToNumerics());
        foreach (int x in _drive.Wait(360)) yield return x;
        // What is drawn there stood up and dressed first (a place's blocks, its water and its rooms stream in): never a shot before it.
        foreach (int x in UntilQuiet(false, at, 30f)) yield return x;
        Vector3 view = (at - eye).Normalized();
        Vector3 strafe = view.Cross(Vector3.Up).Normalized();
        if (strafe == Vector3.Zero) strafe = Vector3.Right;
        var frames = new List<Image>();
        Rect2I box = default;
        for (int i = 0; i < 60; i++)
        {
            Vector3 e = eye + strafe * (i / 59f - 0.5f) * 0.5f;
            _game.FixedCamera = new Transform3D(Basis.LookingAt(at - e, MathF.Abs(view.Y) > 0.98f ? Vector3.Forward : Vector3.Up), e);
            yield return 0;
            yield return 0;
            if (i == 0)
            {
                // The subject: a 1.2 m square on its face, round the spot, as it falls on the screen.
                Camera3D cam = _game.GetViewport().GetCamera3D();
                Vector3 u = normal.Cross(MathF.Abs(normal.Y) > 0.9f ? Vector3.Forward : Vector3.Up).Normalized(), w = normal.Cross(u);
                var pts = new[] { -1f, 1f }.SelectMany(a => new[] { -1f, 1f }.Select(b => cam.UnprojectPosition(at + (u * a + w * b) * 0.6f))).ToList();
                Vector2 lo = pts.Aggregate((p, q) => p.Min(q)), hi = pts.Aggregate((p, q) => p.Max(q));
                Vector2I size = _game.GetViewport().GetVisibleRect().Size is var s ? new Vector2I((int)s.X, (int)s.Y) : default;
                var l = new Vector2I(Math.Clamp((int)lo.X, 0, size.X - 1), Math.Clamp((int)lo.Y, 0, size.Y - 1));
                var h = new Vector2I(Math.Clamp((int)hi.X, 0, size.X - 1), Math.Clamp((int)hi.Y, 0, size.Y - 1));
                box = new Rect2I(l, (h - l).Max(new Vector2I(1, 1)));
            }
            frames.Add(_game.GetViewport().GetTexture().GetImage());
        }
        _game.FixedCamera = null;
        // Flicker: pixels in the subject changing colour by over 0.15 in a channel from one frame to the next.
        long changed = 0, seen = 0;
        for (int i = 1; i < frames.Count; i++)
            for (int y = box.Position.Y; y < box.End.Y; y += 2)
                for (int x = box.Position.X; x < box.End.X; x += 2)
                {
                    Color a = frames[i - 1].GetPixel(x, y), b = frames[i].GetPixel(x, y);
                    seen++;
                    if (MathF.Max(MathF.Abs(a.R - b.R), MathF.Max(MathF.Abs(a.G - b.G), MathF.Abs(a.B - b.B))) > 0.15f) changed++;
                }
        float share = seen == 0 ? 0f : changed / (float)seen;
        GD.Print(string.Format(CultureInfo.InvariantCulture, "ZSHOT flicker {0} {1:F4} over {2}x{3} px at {4} from {5}", kind, share, box.Size.X, box.Size.Y, W(at), W(eye)));
        // The sheet: frames 0, 12, 24, 36, 48 and 59 at half size, the subject outlined.
        int fw = frames[0].GetWidth() / 2, fh = frames[0].GetHeight() / 2;
        var sheet = Image.CreateEmpty(fw * 3, fh * 2, false, Image.Format.Rgba8);
        int[] pick = { 0, 12, 24, 36, 48, 59 };
        for (int k = 0; k < pick.Length; k++)
        {
            Image f = (Image)frames[pick[k]].Duplicate();
            f.Convert(Image.Format.Rgba8);
            for (int x = box.Position.X; x < box.End.X; x++) { f.SetPixel(x, box.Position.Y, Colors.Magenta); f.SetPixel(x, box.End.Y - 1, Colors.Magenta); }
            for (int y = box.Position.Y; y < box.End.Y; y++) { f.SetPixel(box.Position.X, y, Colors.Magenta); f.SetPixel(box.End.X - 1, y, Colors.Magenta); }
            f.Resize(fw, fh);
            sheet.BlitRect(f, new Rect2I(0, 0, fw, fh), new Vector2I(k % 3 * fw, k / 3 * fh));
        }
        sheet.SavePng(file);
        // The subject's crop at full size from the first two frames, side by side: where it fights, the two differ.
        var crop = Image.CreateEmpty(box.Size.X * 2, box.Size.Y, false, Image.Format.Rgba8);
        for (int k = 0; k < 2; k++)
        {
            Image f = (Image)frames[k * 30].Duplicate();
            f.Convert(Image.Format.Rgba8);
            crop.BlitRect(f, box, new Vector2I(k * box.Size.X, 0));
        }
        crop.SavePng(System.IO.Path.ChangeExtension(file, null) + "-crop.png");
    }
}
