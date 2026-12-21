using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Terrain;
using Godot;
using Planets.Gen;
using PlanetSurface.World;
using Slice.Game;
using Slice.Places;
using Int3 = PoiGenerator.Gen.Int3;
using Slice.Surface;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The sea's dry mask made on a worker is the mask the main thread made (root-fix-tasks.md, T4.10: it cost 27 to 36 ms of a frame
/// each time the eye had gone 48 m). A world of the run's kind with places dug below the sea's level where the sea is drawn but the
/// ground holds none (fresh seeds of its kind till one has them); at a run of eye positions walked past each, over its edge and past
/// the planet's seam, the mask built as <see cref="DryMask"/> builds it and as KeepDry built it before (kept here, texel by texel
/// with an image) are the same texel for texel, the columns dug under the sea marked in both. Then in the game: stood in one of
/// those places (in a room of it below the sea's level when one stands there, else on its pad), the mask the sea is shown is the one built there, its texture holds it, and the spot is
/// kept dry. --shots=dir: a picture from there, across the place, where the sea's sheet hung.
///
/// Run: tools\test.ps1 -Project prototypes/slice -Scene res://tests/DryMaskTest.tscn -Extra '--type=dune'
/// </summary>
public partial class DryMaskTest : Node
{
    const int Tries = 16, Spots = 8;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Game.Game _game;
    Driver _drive;
    Vector3? _hold;
    WorldChoice _world;
    PlanetWorld _built;
    List<TerrainStamp> _spots;

    static string Arg(string name) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];

    public override void _Ready()
    {
        Backstop.Limit(10);
        ProcessPhysicsPriority = 100;
        foreach (WorldChoice w in WorldChoice.Tested.Rerolls().Take(Tries))
        {
            StartPlace place = w.Place();
            PlanetWorld built = PlanetWorld.Build(place.Body.Spec, SurfaceZone.PoiCatalog, place.Context(w.Force));
            List<TerrainStamp> spots = Kept(built);
            GD.Print($"DRY {w}: {spots.Count} places dug below the sea where it is drawn and the ground holds none");
            if (spots.Count == 0) continue;
            (_world, _built, _spots) = (w, built, spots);
            break;
        }
        if (_world == null)
        {
            Fail($"SET-UP MISS: no place dug below the sea where it is drawn in {Tries} fresh {WorldChoice.Tested.Kind} worlds");
            Wildlife.Shutdown.Quit(this, 1);
            return;
        }
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_run == null) return;
        if (_hold is Vector3 hold) _game.Survivor.PlaceOutside(hold.ToNumerics());
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    /// <summary>The places whose footprint the mask keeps dry somewhere over the sea: dug below its level, a texel of the footprint on a sea cell where the ground holds no water.</summary>
    static List<TerrainStamp> Kept(PlanetWorld w)
    {
        PlanetTerrainSource src = w.Source;
        return src.Stamps.Where(st => st.Shape != StampShape.Road && st.CarveBottom < src.WaterLevel && Dry(w, st).Any()).ToList();
    }

    /// <summary>A footprint's texels (canonical, whole metres) on a sea cell where the ground holds no water.</summary>
    static IEnumerable<(int X, int Z)> Dry(PlanetWorld w, TerrainStamp st)
    {
        for (int z = st.MinZ; z <= st.MaxZ; z++)
        for (int x = st.MinX; x <= st.MaxX; x++)
        {
            double cx = Mathx.WrapX(x + 0.5, w.Width), cz = Mathx.Wrap(z + 0.5, w.Height);
            if (w.Map.IsSea(cx, cz) && !w.Source.WaterSurfaceAt(cx, cz, out _)) yield return ((int)Math.Floor(cx), (int)Math.Floor(cz));
        }
    }

    IEnumerable<int> Scenario()
    {
        // ---- Both ways, along walks past the places ----
        PlanetWorld w = _built;
        var rng = new Random((int)(_world.Seed % int.MaxValue));
        List<TerrainStamp> walked = _spots.OrderBy(_ => rng.Next()).Take(Spots).ToList();
        // The columns dug: some of each place's dry texels (as DugDry keeps them), and some beside them and across the seam.
        var dug = new List<(int X, int Z)>();
        foreach (TerrainStamp st in walked)
        {
            dug.AddRange(Dry(w, st).Where((_, n) => n % 5 == 0));
            dug.Add(((int)Mathx.WrapX(st.MaxX + 23, w.Width), (int)Mathx.Wrap(st.MinZ - 9, w.Height)));
        }
        dug.Add(((int)w.Width - 1, 40));
        dug.Add((0, 41));
        int eyes = 0, texels = 0, marked = 0, dugIn = 0, unmarkedWalks = 0;
        var wrong = new List<string>();
        foreach (TerrainStamp st in walked)
        {
            float angle = (float)(rng.NextDouble() * Math.Tau);
            var way = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
            var mid = new Vector3((st.MinX + st.MaxX) * 0.5f, 0f, (st.MinZ + st.MaxZ) * 0.5f);
            int walkMarked = 0;
            for (float s = -260f; s <= 260f; s += 23.7f)
            {
                Vector3 eye = mid + way * s + new Vector3(0.37f, 0f, 0.81f);
                var (m, d, diff) = Both(w, eye, dug);
                eyes++;
                texels += DryMask.Texels * DryMask.Texels;
                marked += m;
                walkMarked += m;
                dugIn += d;
                if (diff != null && wrong.Count < 6) wrong.Add($"at ({eye.X:F1}, {eye.Z:F1}): {diff}");
            }
            if (walkMarked == 0) unmarkedWalks++;
        }
        // Over the seam: the eye just inside x = 0, the planet's far edge in reach.
        foreach (float x in new[] { 1.3f, (float)w.Width - 2.6f })
        {
            var (m, d, diff) = Both(w, new Vector3(x, 0f, 40.5f), dug);
            eyes++;
            dugIn += d;
            if (diff != null && wrong.Count < 6) wrong.Add($"at the seam ({x:F1}, 40.5): {diff}");
        }
        Check(eyes > 0 && marked > 0 && unmarkedWalks == 0 && dugIn > 0 && wrong.Count == 0,
            $"the dry mask built on a worker is the one built on the main thread, texel for texel, at {eyes} eye positions walked past {walked.Count} places dug below the sea " +
            $"({texels} texels, {marked} of them kept dry by places, {dugIn} dug columns marked; walks that marked none {unmarkedWalks}){(wrong.Count > 0 ? ": " + string.Join("; ", wrong) : "")}");
        yield return 0;

        // ---- In the game: stood in one ----
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = _world };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying(300)) yield return x;
        SurfaceZone zone = _game.Zone;
        Vector3 start = zone.Start;
        TerrainStamp near = _spots.OrderBy(st => zone.Planet.NearestCopy(new Vector3(st.MinX, 0f, st.MinZ), start).DistanceTo(start)).First();
        var dry = Dry(zone.Planet, near).ToList();
        (int X, int Z) stand = dry[dry.Count / 2];
        Vector3 at = zone.Planet.NearestCopy(new Vector3(stand.X + 0.5f, 0f, stand.Z + 0.5f), start);
        float water = zone.Planet.Source.WaterLevel;
        // Over the place's pad first, till the place stands; then in a room of it below the sea's level, under the most open sky.
        Vector3 feet = new(at.X, zone.Planet.Source.SurfaceHeight(stand.X + 0.5, stand.Z + 0.5) + 1.5f, at.Z);
        int taken = zone.DryRedraws;
        _hold = feet;
        Place place = null;
        var wait = Stopwatch.StartNew();
        while (place == null && wait.Elapsed.TotalSeconds < 60)
        {
            yield return 0;
            place = zone.Places.Standing.FirstOrDefault(q => q.Memory?.Inst?.Blocks is { } g && g.InBounds(Cell(q.FromWorld(new Vector3(at.X, q.ToWorld(new Vector3(0f, g.Min.Y + g.Size.Y / 2, 0f)).Y, at.Z)))));
        }
        string room = "no place stood there: the pad";
        while ((zone.DryMaking || zone.DryShown is not { } round || new Vector2(round.At.X - feet.X, round.At.Z - feet.Z).Length() >= 48f) && wait.Elapsed.TotalSeconds < 90) yield return 0;
        if (place != null)
        {
            var nav = place.Nav();
            var g = place.Memory.Inst.Blocks;
            var best = (Open: -1, Cell: default(Int3));
            for (int y = g.Min.Y; y < g.Min.Y + g.Size.Y; y++)
            for (int z = g.Min.Z; z < g.Min.Z + g.Size.Z; z++)
            for (int x = g.Min.X; x < g.Min.X + g.Size.X; x++)
            {
                var c = new Int3(x, y, z);
                Vector3 cw = place.ToWorld(new Vector3(x + 0.5f, y, z + 0.5f));
                if (cw.Y + 1.7f >= water || !nav.Standable(c) || !zone.KeptDry(cw.X, cw.Z)) continue;
                int open = 0;
                for (int up = y + 2; up < g.Min.Y + g.Size.Y && g.Get(new Int3(x, up, z)).Type == PoiGenerator.Gen.BlockType.Air; up++) open++;
                if (open > best.Open) best = (open, c);
            }
            if (best.Open >= 0)
            {
                feet = place.ToWorld(new Vector3(best.Cell.X + 0.5f, best.Cell.Y, best.Cell.Z + 0.5f));
                room = $"a room of {place.Name} at its cell {best.Cell}, {best.Open} m open above the head";
            }
            else room = $"no room of {place.Name} below the sea's level is kept dry: the pad";
        }
        _hold = feet;
        GD.Print($"DRY stood at ({feet.X:F1}, {feet.Y:F1}, {feet.Z:F1}), {room}: a place's footprint {near.MinX}..{near.MaxX} x {near.MinZ}..{near.MaxZ}, dug to {near.CarveBottom:F1} m, the sea at {water:F1} m; {dry.Count} of its texels kept dry");
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        while (zone.DryMaking) yield return 0;
        var shown = zone.DryShown;
        byte[] rebuilt = new byte[DryMask.Texels * DryMask.Texels];
        if (shown is { } sh) DryMask.Places(zone.Planet, sh.At, rebuilt);
        int differ = shown is { } s2 ? s2.Texels.Where((b, n) => b != rebuilt[n]).Count() : -1;
        byte[] uploaded = zone.DryUploaded;
        // (Read back from the renderer only with a screen: headless, the stand-in renderer keeps no texels.)
        bool screen = DisplayServer.GetName() != "headless";
        int upDiffer = !screen ? 0 : shown is { } s3 && uploaded?.Length == s3.Texels.Length ? s3.Texels.Where((b, n) => b != uploaded[n]).Count() : -1;
        Check(zone.DryRedraws > 0 && shown is { } s4 && new Vector2(s4.At.X - feet.X, s4.At.Z - feet.Z).Length() < 48f && differ == 0 && upDiffer == 0 && zone.KeptDry(feet.X, feet.Z) && zone.DryWorstMs < 4,
            $"stood at a place dug below the sea ({room}), the sea's dry mask is taken from its worker round the eye ({zone.DryRedraws} taken, {zone.DryRedraws - taken} since it moved, {(shown is { } s5 ? $"{new Vector2(s5.At.X - feet.X, s5.At.Z - feet.Z).Length():F1} m from it" : "none")}), " +
            $"is the mask built there ({differ} texels differ), its texture holds it ({(screen ? $"{upDiffer} differ" : "not read back: no screen")}), and keeps the spot dry ({zone.KeptDry(feet.X, feet.Z)}); " +
            $"its worst on the main thread {zone.DryWorstMs:F2} ms, its last on the worker {zone.DryWorkerMs:F1} ms");
        if (Arg("shots") is { } dir)
        {
            // Up through the opening over the room, a little toward the sea: where the sea's sheet hung at its level over the dig.
            Vector3 sea = zone.Planet.NearestCopy(new Vector3((near.MinX + near.MaxX) * 0.5f + 0.5f, 0f, (near.MinZ + near.MaxZ) * 0.5f + 0.5f), feet);
            Vector3 away = new Vector3(feet.X - sea.X, 0f, feet.Z - sea.Z);
            away = away.LengthSquared() < 1f ? Vector3.Right : away.Normalized();
            Vector3 look = feet + Vector3.Up * 8f + away * 5f;
            foreach (int x in _drive.Tap(Key.L)) yield return x;
            for (int i = 0; i < 60; i++) { _drive.Face(look); yield return 0; }
            System.IO.Directory.CreateDirectory(dir);
            string file = System.IO.Path.Combine(dir, $"dry-{_world.Kind}-{_world.Seed}.png");
            GetViewport().GetTexture().GetImage().SavePng(file);
            GD.Print($"DRY picture: {file}");
            for (int i = 0; i < 30; i++) { _drive.Face(feet + away * 10f + Vector3.Up * 1.5f); yield return 0; }
            file = System.IO.Path.Combine(dir, $"dry-{_world.Kind}-{_world.Seed}-level.png");
            GetViewport().GetTexture().GetImage().SavePng(file);
            GD.Print($"DRY picture: {file}");
        }
        _hold = null;
        _game.QueueFree();
        yield return 0;
    }

    static Int3 Cell(Vector3 local) => new((int)MathF.Floor(local.X), (int)MathF.Floor(local.Y), (int)MathF.Floor(local.Z));

    /// <summary>The mask round an eye both ways: the texels kept dry by places (the reference's count), the dug columns in reach, and what differs (null when nothing does).</summary>
    static (int Marked, int Dug, string Diff) Both(PlanetWorld w, Vector3 eye, List<(int X, int Z)> dug)
    {
        (Image old, int marked, int dugIn) = Before(w, eye, dug);
        byte[] was = old.GetData();
        byte[] now = new byte[DryMask.Texels * DryMask.Texels];
        DryMask.Places(w, eye, now);
        foreach (var (x, z) in dug) DryMask.Dug(w, now, eye, x, z);
        int differ = 0, first = -1;
        for (int t = 0; t < now.Length; t++)
            if (now[t] != was[t]) { differ++; if (first < 0) first = t; }
        return (marked, dugIn, differ == 0 ? null : $"{differ} texels differ, the first ({first % DryMask.Texels}, {first / DryMask.Texels}): {was[first]} before, {now[first]} now");
    }

    /// <summary>The mask as KeepDry built it on the main thread before the worker (an image, a texel at a time), kept here as the reference.</summary>
    static (Image Mask, int Marked, int Dug) Before(PlanetWorld planet, Vector3 eye, List<(int X, int Z)> dug)
    {
        const int DryTexels = DryMask.Texels;
        Image dry = Image.CreateEmpty(DryTexels, DryTexels, false, Image.Format.R8);
        dry.Fill(Colors.Black);
        PlanetTerrainSource src = planet.Source;
        float ox = MathF.Floor(eye.X) - DryTexels / 2, oz = MathF.Floor(eye.Z) - DryTexels / 2;
        int marked = 0, dugIn = 0;
        foreach (TerrainStamp st in src.Stamps)
        {
            if (st.Shape == StampShape.Road || st.CarveBottom >= src.WaterLevel) continue;
            Vector3 at = planet.NearestCopy(new Vector3(st.MinX, 0f, st.MinZ), eye);
            int i0 = (int)(at.X - ox), k0 = (int)(at.Z - oz), w = st.MaxX - st.MinX + 1, d = st.MaxZ - st.MinZ + 1;
            if (i0 + w < 0 || k0 + d < 0 || i0 >= DryTexels || k0 >= DryTexels) continue;
            for (int k = Math.Max(0, k0); k < Math.Min(DryTexels, k0 + d); k++)
            for (int i = Math.Max(0, i0); i < Math.Min(DryTexels, i0 + w); i++)
            {
                double x = Mathx.WrapX(ox + i + 0.5, planet.Width), z = Mathx.Wrap(oz + k + 0.5, planet.Height);
                if (src.WaterSurfaceAt(x, z, out _)) continue;
                dry.SetPixel(i, k, Colors.White);
                marked++;
            }
        }
        foreach (var (cx, cz) in dug)
        {
            Vector3 at = planet.NearestCopy(new Vector3(cx, 0f, cz), eye);
            int i = (int)(at.X - MathF.Floor(eye.X)) + DryTexels / 2, k = (int)(at.Z - MathF.Floor(eye.Z)) + DryTexels / 2;
            if (i < 0 || k < 0 || i >= DryTexels || k >= DryTexels) continue;
            dry.SetPixel(i, k, Colors.White);
            dugIn++;
        }
        return (dry, marked, dugIn);
    }
}
