using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using GalHack.Testing;
using PhysicsSandbox.Bridges;
using PlanetSurface.Poi;
using Slice.Construction;
using Slice.Game;
using Slice.Places;
using Slice.Ui;
using Slice.Vessels;
using Wildlife;
using Structure = GalHack.Structures.Structure;
using N = System.Numerics;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>
/// Proof frames of the one door, by day, a 1.8 m figure standing at it: "doorway" is a place's way in
/// (--family=a,b,c, the nearest of the first the world has), "doorblock" the player's one-block door set
/// into the Outpost's wall by the building rules, shut (the view's --out) and open (the same name, -open); "doorwall"
/// every style and size in one wall, shut, half open and open, and frame by frame as they swing.
/// </summary>
public partial class Staging
{
    IEnumerable<int> DoorViews(string view) => view switch
    {
        "doorway" => Doorway(),
        "doorblock" => DoorBlock(),
        "doorwall" => DoorWallView(),
        "lampwalls" => LampWallsView(),
        "lampship" => LampShipView(),
        "doorsheet" => DoorSheetView(),
        "doorlock" => DoorLockView(),
        _ => ProofViews(view),
    };

    /// <summary>A plain figure 1.8 m tall, its feet on a point: the person every door is measured against.</summary>
    Node3D Figure(Vector3 feet)
    {
        var body = new MeshInstance3D
        {
            Name = "Figure 1.8 m", Mesh = new CapsuleMesh { Radius = 0.25f, Height = 1.8f }, Position = feet + Vector3.Up * 0.9f,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.35f, 0.2f), Roughness = 0.8f },
        };
        _game.Zone.AddChild(body);
        return body;
    }

    /// <summary>Frames a door from out in front and a little to one side, eye high, the figure beside it.</summary>
    IEnumerable<int> FrameDoor(Vector3 foot, Vector3 outward, Vector3 along, float width)
    {
        Figure(foot + outward * 1.5f + along * (width * 0.3f));
        Vector3 eye = foot + outward * 7.5f - along * 2.5f + Vector3.Up * 1.7f;
        // The sleeper stands behind the camera, out of the frame.
        Vector3 behind = foot + outward * 10f;
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(behind.X, behind.Z) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled(20)) yield return x;
        _game.FixedCamera = new Transform3D(Basis.LookingAt((foot + Vector3.Up * 1.6f - eye).Normalized(), Vector3.Up), eye);
        if (_args.GetValueOrDefault("hud") == "0") _game.Visor.Visible = false;
        // Daylight where the door is: the clock tells the map middle's solar time, and the hour runs with the longitude.
        double lon = ((foot.X / _game.Zone.Planet.Width) % 1.0 + 1.0) % 1.0;
        Harness.TimeOfDay(_game.Zone, ((Num("time", 0.45) - Num("lonsign", 1) * (lon - 0.5)) % 1.0 + 1.0) % 1.0);
        foreach (int x in _drive.Wait(90)) yield return x;
    }

    /// <summary>A place's way in by day, a figure at its door; --ruin=shop (or wayside, shed...) a small roadside ruin's instead.</summary>
    IEnumerable<int> Doorway()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.45));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        if (_args.TryGetValue("ruin", out string what))
        {
            var planet = _game.Zone.Planet;
            Vector3 from = _game.Survivor.WorldFeet;
            float Away(PlanetSurface.Infra.FlavourRuin r) => planet.NearestCopy(new Vector3((float)r.Center.X, from.Y, (float)r.Center.Z), from).DistanceTo(from);
            static List<PoiGenerator.Gen.Int3> WayIn(PoiGenerator.Gen.Layout l) => l.ExitCells.Count > 0 ? l.ExitCells
                : l.Doorways.Where(d => d.ModuleA == l.EntranceModule || d.ModuleB == l.EntranceModule).Select(d => d.Cells).FirstOrDefault() ?? new List<PoiGenerator.Gen.Int3>();
            // --jammed=1: one whose way in has a door stuck part open (spawned here as its tile spawns it).
            bool jammed = _args.GetValueOrDefault("jammed") == "1";
            bool Stuck(PlanetSurface.Infra.FlavourRuin r)
            {
                if (!jammed) return true;
                var inst = r.Spawn(planet.Profile, planet.Source);
                return WayIn(r.Layout).Any(c => inst.Blocks.Get(c) is { Type: PoiGenerator.Gen.BlockType.Door } b && b.Variant == PoiGenerator.Gen.DoorState.Jammed);
            }
            var ruin = what.Split(',').Select(t => planet.Infra.Ruins.Where(r => r.Blast < 0.05f && r.Family.Tags.Contains(t) && WayIn(r.Layout).Count > 0).OrderBy(Away).Take(jammed ? 60 : 1).FirstOrDefault(Stuck)).FirstOrDefault(r => r != null);
            if (ruin == null) GD.Print($"(doorway: ruins here: {string.Join(", ", planet.Infra.Ruins.GroupBy(r => r.Family.Id).Select(g => $"{g.Key} {g.Count()}"))})");
            if (ruin == null) { GD.Print($"(doorway: no {what} ruin on this world)"); yield break; }
            var exit = WayIn(ruin.Layout);
            PoiGenerator.Gen.Int3 l0 = exit.Aggregate(PoiGenerator.Gen.Int3.Min), h0 = exit.Aggregate(PoiGenerator.Gen.Int3.Max), f0 = PoiGenerator.Gen.Dirs.Vec(ruin.Layout.EntranceFacing);
            Vector3 at = planet.NearestCopy(new Vector3(ruin.OriginX + (l0.X + h0.X + 1) * 0.5f, ruin.OriginY + l0.Y, ruin.OriginZ + (l0.Z + h0.Z + 1) * 0.5f), from);
            Vector3 o0 = new(f0.X, 0f, f0.Z);
            Vector3 near = at + o0 * 12f;
            _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(near.X, near.Z) + Vector3.Up * 0.2f).ToNumerics());
            foreach (int x in _drive.UntilSettled()) yield return x;
            foreach (int x in _drive.Wait(600)) yield return x;
            GD.Print($"(doorway: {ruin.Layout.Name} [{ruin.Family.Id}] {ruin.State}, {h0.Y - l0.Y + 1} m tall, at {at})");
            foreach (int x in FrameDoor(at, o0, new Vector3(MathF.Abs(f0.Z), 0f, MathF.Abs(f0.X)), Math.Max(h0.X - l0.X, h0.Z - l0.Z) + 1)) yield return x;
            yield break;
        }
        // The nearest standing place of the families named (a ruin's way in may have fallen), else the nearest at all.
        Vector3 here = _game.Survivor.WorldFeet;
        var named = _args.GetValueOrDefault("family", "").Split(',');
        PoiSite site = _game.Zone.Planet.Pois.Where(x => named.Contains(x.Family.Id) && x.Instance?.State is not PoiGenerator.Gen.PoiState.Ruined)
            .OrderBy(x => Array.IndexOf(named, x.Family.Id)).ThenBy(x => _game.Zone.Places.DistanceTo(x, here)).FirstOrDefault() ?? Proofed();
        if (site == null)
        {
            GD.Print($"(doorway: this world has {string.Join(", ", _game.Zone.Planet.Pois.GroupBy(x => x.Family.Id).Select(g => $"{g.Key} {g.Count()}"))})");
            yield break;
        }
        foreach (int x in GoTo(site, Gate(site) + Vector3.Up * 0.1f)) yield return x;
        Place p = _game.Zone.Places.PlaceOf(site);
        var layout = p.Inst.Layout;
        var cells = layout.ExitCells.Count > 0 ? layout.ExitCells : layout.Doorways.OrderBy(d => (new Vector3(d.Cells[0].X, 0, d.Cells[0].Z) - new Vector3(layout.EntranceCell.X, 0, layout.EntranceCell.Z)).Length()).First().Cells;
        PoiGenerator.Gen.Int3 lo = cells.Aggregate(PoiGenerator.Gen.Int3.Min), hi = cells.Aggregate(PoiGenerator.Gen.Int3.Max);
        PoiGenerator.Gen.Int3 o = PoiGenerator.Gen.Dirs.Vec(layout.EntranceFacing);
        Vector3 outward = new(o.X, 0f, o.Z), along = new(MathF.Abs(o.Z), 0f, MathF.Abs(o.X));
        Vector3 foot = p.ToWorld(new Vector3((lo.X + hi.X + 1) * 0.5f, lo.Y, (lo.Z + hi.Z + 1) * 0.5f));
        GD.Print($"(doorway: {site.Name} [{site.Family.Id}], {hi.Y - lo.Y + 1} m tall, {Math.Max(hi.X - lo.X, hi.Z - lo.Z) + 1} m wide, at {foot})");
        foreach (int x in FrameDoor(foot, outward, along, Math.Max(hi.X - lo.X, hi.Z - lo.Z) + 1)) yield return x;
    }

    /// <summary>
    /// The Outpost set down through the Blueprints tab, then a door placed into its west wall by the building
    /// rules: a wall block taken out, the door (one block, 2 m) put in. Shut, then open.
    /// </summary>
    IEnumerable<int> DoorBlock()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.45));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Mode = GameMode.Creative; // STAGING: free blocks
        BlueprintsSection tab = _game.Menu.Root.Blueprints;
        LibraryEntry e = tab.Library.Starters.FirstOrDefault(x => x.File == "outpost.gbp");
        if (e == null) { GD.Print("(no outpost)"); yield break; }
        Vessel v = null;
        for (int attempt = 0; attempt < 4 && v == null; attempt++)
        {
            Vector3 spot = Play.FlatSpot(_game.Start, 60f + 40f * attempt, 2.2f, 0.5f + attempt * 0.5f, span: 16f);
            Vector3 stand = spot + Vector3.Back * 14f;
            _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(stand.X, stand.Z) + Vector3.Up * 0.2f).ToNumerics());
            foreach (int x in _drive.UntilSettled(20)) yield return x;
            _game.Survivor.Yaw = 0f;
            _game.Survivor.Pitch = 0f;
            foreach (int x in Play.OpenMenu(MenuTab.Blueprints)) yield return x;
            foreach (int x in _drive.ClickWidget($"bp:entry:{tab.Library.All.ToList().IndexOf(e)}")) yield return x;
            foreach (int x in _drive.ClickWidget("bp:place")) yield return x;
            WholePlacement job = _game.Builder.Placing;
            for (int t = 0; t < 600 && job != null && !job.Done; t++) yield return 0;
            v = job?.Vessel;
            foreach (int x in Play.CloseMenu()) yield return x;
        }
        if (v == null) { GD.Print("(the outpost would not go down)"); yield break; }
        Structure s = v.Structure;
        // The west wall (x -3): take a block out of its foot and put the door in.
        var foot = new Int3(-3, 0, -3);
        Building.Remove(s, foot, null);
        Orientations.TryParse("+y-x", out int rot);
        PlaceError placed = Building.Place(s, foot, Building.Make(s, s.Catalogue.Type("door"), null, rot), Claim.None);
        v.ApplyEdits();
        GD.Print($"(door block: {placed}, {s.TypeOf(s.Get(foot)).Id}, over it {(s.Has(foot + Int3.UnitY) ? s.TypeOf(s.Get(foot + Int3.UnitY)).Id : "nothing")})");
        foreach (int x in _drive.Wait(30)) yield return x;
        float size = s.Grid.CellSize;
        Vector3 bottom = v.ToWorld(StructureBridge.CellCenter(s, foot) - N.Vector3.UnitY * (size * 0.5f));
        Vector3 outward = (v.ToWorld(StructureBridge.CellCenter(s, foot) - N.Vector3.UnitX) - v.ToWorld(StructureBridge.CellCenter(s, foot))).Normalized();
        Vector3 along = new(-outward.Z, 0f, outward.X);
        foreach (int x in FrameDoor(bottom, outward, along, 0.88f * size)) yield return x;
        string shut = _args.GetValueOrDefault("out", "doorblock.png");
        foreach (int x in Shot(shut)) yield return x;
        // Your own doors open as you come up and shut behind you: held open as if someone stood in it.
        var feet = _game.Doors.Feet;
        Vector3 inDoor = v.ToWorld(StructureBridge.CellCenter(s, foot)) - Vector3.Up * 0.9f;
        _game.Doors.Feet = () => new[] { inDoor };
        _game.Doors.Use(v, foot);
        foreach (int x in _drive.Wait(120)) yield return x;
        GD.Print($"(door block open: {s.Get(foot).Open})");
        foreach (int x in Shot(shut.Replace(".png", "-open.png"))) yield return x;
        _game.Doors.Feet = feet;
        foreach (int x in _drive.Wait(120)) yield return x;
    }

    /// <summary>
    /// The drawings of the doors (--sizes=2,4; --out=DIR): each style and size on the ground, from a sleeper's eye height out in front and a
    /// little to one side, shut, half open and open; the first of each size close to; and straight ahead through each shut one from 1 m back.
    /// </summary>
    IEnumerable<int> DoorSheetView()
    {
        string dir = _args.GetValueOrDefault("out", "doors");
        System.IO.Directory.CreateDirectory(dir);
        Harness.TimeOfDay(_game.Zone, Num("time", 0.42));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        foreach (int x in _drive.Wait(2)) yield return x;
        int[] sizes = _args.GetValueOrDefault("sizes", "2-4").Split('-').Select(int.Parse).ToArray();
        Vector3 spot = Play.FlatSpot(_game.Start, 70f, span: 24f);
        // Mid-morning where the wall stands (the hour runs with the longitude), the sun on its front from one side, so every raised part shows.
        double lon = ((spot.X / _game.Zone.Planet.Width) % 1.0 + 1.0) % 1.0;
        Harness.TimeOfDay(_game.Zone, ((Num("time", 0.42) - (lon - 0.5)) % 1.0 + 1.0) % 1.0);
        foreach (int x in _drive.Wait(2)) yield return x;
        Vector3 sun = _game.Zone.ToSunAt(spot);
        GD.Print($"  (the sun over the wall: {sun:F2})");
        var (v, doors) = DoorWall.Build(_game, spot, MathF.Atan2(sun.X, sun.Z) + 0.6f, sizes, _args.GetValueOrDefault("wall", "hardened-plated"));
        Structure s = v.Structure;
        Playthrough.Clearing(_game.Zone, spot, 90f); // STAGING: the trees felled, their shade with them
        _game.Doors.Feet = () => Array.Empty<Vector3>(); // STAGING: nobody by them: they move when they are told to
        Vector3 At(float x, float y, float z) => v.ToWorld(new N.Vector3(x, y, z) * s.Grid.CellSize);
        void Look(Vector3 from, Vector3 to) => _game.FixedCamera = new Transform3D(Basis.LookingAt((to - from).Normalized(), Vector3.Up), from);
        Vector3 stand = At(3.5f, 0f, 6.5f); // (behind the camera)
        _game.Survivor.PlaceOutside((stand + Vector3.Up * 1.5f).ToNumerics());
        foreach (int x in _drive.UntilSettled(20)) yield return x;
        _drive.Face(At(3.5f, 1.6f, 40f)); // away from the wall: a door looked at is outlined
        _game.Visor.Visible = false;
        for (int i = 0; i < 600 && (v.PendingShapes > 0 || v.View.Waiting > 0); i++) yield return 0;
        foreach (int x in _drive.Wait(60)) yield return x;
        foreach (var (name, ajar) in new[] { ("shut", 0f), ("half", 0.5f), ("open", 1f) })
        {
            foreach (Int3 d in doors) s.SetAjar(d, (ajar, ajar));
            foreach (int x in _drive.Wait(5)) yield return x;
            foreach (Int3 d in doors)
            {
                float w = s.TypeOf(s.Get(d)).Size.X, mid = d.X + (w - 1f) / 2f; // (a cell's middle is on the whole number: the deck's top at y 0.5, the wall's front at z 0.5)
                string who = $"{(int)w}{(char)('a' + s.Get(d).Shape)}";
                float back = MathF.Max(0.95f * w, 2.6f);
                Look(At(mid - 0.34f * back, Eyes, 0.5f + back), At(mid + 0.02f * w, 0.5f + w * 0.47f, 0.5f));
                foreach (int x in _drive.Wait(20)) yield return x;
                foreach (int x in Shot($"{dir}/{who}-{name}.png")) yield return x;
                if (name == "half") // the two edges that meet, close to
                {
                    bool level = s.Get(d).Shape is 1 or 3;
                    foreach (int far in new[] { -1, 1 })
                    {
                        if (level) Look(At(mid - 0.2f * w, far < 0 ? 2.1f : 1.1f, 1.9f), At(mid, far < 0 ? 0.6f : 0.5f + w * 0.7f, 0f));
                        else Look(At(mid - far * 0.22f * w, 1.7f, 1.5f), At(mid + far * 0.25f * w, 1.5f, 0f));
                        foreach (int x in _drive.Wait(20)) yield return x;
                        foreach (int x in Shot($"{dir}/{who}-edge{(far < 0 ? 1 : 2)}.png")) yield return x;
                    }
                }
                if (name != "shut") continue;
                Look(At(mid, Eyes, 1.7f), At(mid, Eyes, 0f));
                foreach (int x in _drive.Wait(20)) yield return x;
                foreach (int x in Shot($"{dir}/{who}-through.png")) yield return x;
                Look(At(mid + 0.1f, w + 0.35f, 1.3f), At(mid + 0.2f, w + 0.5f, 0.5f)); // (where its head meets the wall over it)
                foreach (int x in _drive.Wait(20)) yield return x;
                foreach (int x in Shot($"{dir}/{who}-head.png")) yield return x;
                if (s.Get(d).Shape != 3 || w > 3f || !_args.ContainsKey("window")) continue;
                // Its pane under a window's: blocks of glass two wide and two high in the wall over it.
                for (int i = 0; i < 4; i++) s.Set(new Int3(d.X + i % 2, d.Y + (int)w + i / 2, d.Z), Building.Make(s, s.Catalogue.Type("glass-plated")));
                v.ApplyEdits();
                Look(At(mid - 0.6f, Eyes, 1f + w * 1.3f), At(mid, 0.5f + w, 0.5f));
                foreach (int x in _drive.Wait(90)) yield return x;
                foreach (int x in Shot($"{dir}/{who}-window.png")) yield return x;
            }
        }
    }

    /// <summary>A standing sleeper's eyes over a deck whose cells lie at y 0, in its cells.</summary>
    const float Eyes = 0.5f + 1.6f;

    /// <summary>
    /// What a standing sleeper sees through an airlock's two shut 3 m doors (<see cref="DoorWall.Lock"/>; --out=DIR), with the tall window and
    /// with the small one: from the corridor half a metre, one and two metres off the inner door, straight ahead, and from between the two.
    /// </summary>
    IEnumerable<int> DoorLockView()
    {
        string dir = _args.GetValueOrDefault("out", "doors");
        System.IO.Directory.CreateDirectory(dir);
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        Vector3 spot = Play.FlatSpot(_game.Start, 70f, span: 24f);
        double lon = ((spot.X / _game.Zone.Planet.Width) % 1.0 + 1.0) % 1.0;
        Harness.TimeOfDay(_game.Zone, ((Num("time", 0.42) - (lon - 0.5)) % 1.0 + 1.0) % 1.0);
        foreach (int x in _drive.Wait(2)) yield return x;
        Vector3 sun = _game.Zone.ToSunAt(spot);
        var (v, doors) = DoorWall.Lock(_game, spot, MathF.Atan2(sun.X, sun.Z) + 0.6f);
        Structure s = v.Structure;
        Playthrough.Clearing(_game.Zone, spot, 90f); // STAGING: the trees felled
        _game.Doors.Feet = () => Array.Empty<Vector3>(); // STAGING: nobody by them: they stay shut
        Vector3 At(float x, float y, float z) => v.ToWorld(new N.Vector3(x, y, z) * s.Grid.CellSize);
        _game.Survivor.PlaceOutside((At(12.5f, 0.5f, -8.5f) + Vector3.Up * 0.3f).ToNumerics()); // (behind it all)
        foreach (int x in _drive.UntilSettled(20)) yield return x;
        _game.Visor.Visible = false;
        foreach (var (style, name) in new[] { (3, "d"), (1, "b") })
        {
            foreach (Int3 d in doors)
            {
                Block b = s.Get(d);
                b.Shape = (byte)style;
                s.Set(d, b);
            }
            v.ApplyEdits();
            for (int i = 0; i < 600 && (v.PendingShapes > 0 || v.View.Waiting > 0); i++) yield return 0;
            foreach (int x in _drive.Wait(90)) yield return x;
            foreach (var (tag, z) in new[] { ("half", -4f), ("one", -4.5f), ("two", -5.5f), ("between", -2f) })
            {
                _game.FixedCamera = new Transform3D(Basis.LookingAt((At(7f, Eyes, 5f) - At(7f, Eyes, z)).Normalized(), Vector3.Up), At(7f, Eyes, z));
                foreach (int x in _drive.Wait(20)) yield return x;
                foreach (int x in Shot($"{dir}/lock-{name}-{tag}.png")) yield return x;
            }
        }
    }

    /// <summary>
    /// Every door there is, in one wall (<see cref="DoorWall"/>), its front to the sun: how long the frames take as each opens and shuts by
    /// hand; the wall shut, without power, half open and open, the tallest person there is in each 1 m and 2 m wide door; and each tick of a
    /// style's doors swinging, its 1x2 and 2x2 up close and its 5x5, till a second after they shut (--out=DIR).
    /// </summary>
    IEnumerable<int> DoorWallView()
    {
        string dir = _args.GetValueOrDefault("out", "doors");
        System.IO.Directory.CreateDirectory($"{dir}/frames");
        Harness.TimeOfDay(_game.Zone, Num("time", 0.42));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        foreach (int x in _drive.Wait(2)) yield return x;
        float turned = _game.Zone.Sky.ToSun.Z < 0f ? MathF.PI : 0f;
        var (v, doors) = DoorWall.Build(_game, Play.FlatSpot(_game.Start, 70f, span: 24f), turned);
        Structure s = v.Structure;
        _game.Doors.Feet = () => Array.Empty<Vector3>(); // STAGING: nobody by them: they move when they are told to
        Vector3 At(float x, float y, float z) => v.ToWorld(new N.Vector3(x, y, z) * s.Grid.CellSize);
        void Look(float x, float y, float away) => _game.FixedCamera = new Transform3D(Basis.LookingAt((At(x, y, 0f) - At(x, y, away)).Normalized(), Vector3.Up), At(x, y, away));
        int wide = s.Cells().Max(c => c.pos.X), tall = s.Cells().Max(c => c.pos.Y);
        Vector3 stand = At(wide / 2f, 0f, 30f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(stand.X, stand.Z) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled(20)) yield return x;
        _game.Visor.Visible = false;
        Look(wide / 2f, tall / 2f, 17f);
        for (int i = 0; i < 600 && (v.PendingShapes > 0 || v.View.Waiting > 0); i++) yield return 0;
        foreach (int x in _drive.Wait(90)) yield return x;

        // What a frame costs while they swing, one after another and all at once, and while they stand still.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        IEnumerable<int> Timed(string what, int frames, Action<int> each)
        {
            double worst = 0, sum = 0, busiest = 0;
            for (int i = 0; i < frames; i++)
            {
                ulong cycles = PlanetSurface.FrameProbe.Cycles();
                clock.Restart();
                each(i);
                yield return 0;
                double ms = clock.Elapsed.TotalMilliseconds;
                (worst, sum, busiest) = (Math.Max(worst, ms), sum + ms, Math.Max(busiest, (PlanetSurface.FrameProbe.Cycles() - cycles) / PlanetSurface.FrameProbe.CyclesPerMs));
            }
            GD.Print($"(door wall: {what}: worst frame {worst:F1} ms, mean {sum / frames:F1}; worst on the main thread {busiest:F1} ms)");
        }
        foreach (int x in Timed("standing still", 300, _ => { })) yield return x;
        foreach (int x in Timed("each door opened and shut in turn", doors.Count * 60, i => { if (i % 30 == 0) _game.Doors.Use(v, doors[i / 60]); })) yield return x;
        foreach (int x in Timed("all opened and shut at once", 120, i => { if (i % 60 == 0) foreach (Int3 d in doors) _game.Doors.Use(v, d); })) yield return x;
        GD.Print($"(door wall: the sky light's upload, worst {_game.Zone.Light.WorstUploadMs:F2} ms)");
        if (_args.GetValueOrDefault("film") == "0") yield break; // (the times alone)
        foreach (int x in _drive.Wait(90)) yield return x;

        foreach (int x in Shot($"{dir}/shut.png")) yield return x;
        v.PowerOn = false;
        foreach (int x in _drive.Wait(40)) yield return x;
        foreach (int x in Shot($"{dir}/no-power.png")) yield return x;
        v.PowerOn = true;
        foreach (int x in _drive.Wait(40)) yield return x;
        foreach (Int3 d in doors) s.SetAjar(d, (0.5f, 0.5f));
        foreach (int x in _drive.Wait(5)) yield return x;
        foreach (int x in Shot($"{dir}/half.png")) yield return x;
        foreach (Int3 d in doors) s.SetAjar(d, null);
        foreach (int x in _drive.Wait(5)) yield return x;

        // A style's doors, by their rows: its two smallest from two metres off, then its largest.
        var rows = doors.GroupBy(d => d.Y).Select(r => (Doors: r.ToList(), Style: s.LookOf(s.Get(r.First())).StyleName.ToLowerInvariant().Replace(' ', '-'))).ToList();
        var views = new List<(string Name, List<Int3> Doors, Action Look, Rect2I Crop)>();
        Vector2I screen = (Vector2I)_game.GetViewport().GetVisibleRect().Size;
        foreach (var (row, style) in rows)
        {
            N.Vector3 big = s.CentreOf(row[^1], s.Get(row[^1])), small = s.CentreOf(row[1], s.Get(row[1]));
            views.Add(($"{style}-small", row, () => Look(2.5f, small.Y, 2.6f), new Rect2I(screen.X / 2 - 700, screen.Y / 2 - 390, 1400, 780)));
            views.Add(($"{style}-5x5", row, () => Look(big.X, big.Y, 4.4f), new Rect2I(screen.X / 2 - 500, screen.Y / 2 - 500, 1000, 1000)));
        }
        foreach (var (name, row, look, crop) in views)
        {
            look();
            foreach (int x in _drive.Wait(30)) yield return x;
            for (int i = 0; i < 130; i++)
            {
                if (i is 4 or 44) foreach (Int3 d in row) _game.Doors.Use(v, d);
                yield return 0;
                _game.GetViewport().GetTexture().GetImage().GetRegion(crop).SavePng($"{dir}/frames/{name}-{i:000}.png");
            }
        }

        foreach (Int3 d in doors) _game.Doors.Use(v, d);
        var people = new List<Walker>();
        foreach (Int3 d in doors)
        {
            GalHack.Structures.BlockType t = s.TypeOf(s.Get(d));
            if (t.Size.X > 2) continue;
            Species one = _game.Zone.Wildlife.Life.People.Person(Hash.Of((ulong)Rolls.Of(nameof(DoorWallView)).NextInt64(), (ulong)people.Count), PersonRole.Guard);
            one.Figure.Height = Wildlife.Figure.HeightCap;
            one.Figure.Measure(); // (crown and all, to the cap)
            var f = new Walker { Rig = new HumanRig(one), Yaw = turned + MathF.PI, Pos = v.ToWorld((s.CentreOf(d, s.Get(d)) - N.Vector3.UnitY * (t.Size.Y / 2f - 0.01f)) * s.Grid.CellSize), View = new PersonView { Name = $"Tallest{people.Count}" } };
            _game.Zone.AddChild(f.View);
            f.View.Build(f.Rig, PersonView.Prepare(f.Rig));
            Show(f, people.Count, 5f, 1f / 60f, 0f);
            people.Add(f);
            GD.Print($"(door wall: {one.Figure.Top:F2} m in {t.Id})");
        }
        foreach (int x in _drive.Wait(90)) yield return x;
        foreach (var (name, _, look, _) in views)
        {
            look();
            foreach (int x in _drive.Wait(5)) yield return x;
            foreach (int x in Shot($"{dir}/{name}-open.png")) yield return x;
        }
        Look(wide / 2f, tall / 2f, 17f);
        foreach (int x in _drive.Wait(5)) yield return x;
        foreach (int x in Shot($"{dir}/open.png")) yield return x;
        GD.Print($"(door wall: {doors.Count} doors in {dir})");
    }
}
