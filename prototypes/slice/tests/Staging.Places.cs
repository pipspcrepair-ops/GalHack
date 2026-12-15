using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using Slice.Ui;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>
/// The screenshot views of the planet's places. A view stages its moment by moving the sleeper
/// there (screenshots only; the real-player test walks), lets the place stand up in its own time,
/// and then uses the game's own controls.
/// </summary>
public sealed partial class Staging
{
    /// <summary>Puts the sleeper on a spot and waits until the place near it stands and the ground is in.</summary>
    IEnumerable<int> GoTo(PoiSite site, Vector3 feet)
    {
        _game.Survivor.PlaceOutside(feet.ToNumerics());
        for (int i = 0; i < 1800 && _game.Zone.Places.PlaceOf(site) is not { Ready: true }; i++) yield return 0;
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.Wait(60)) yield return x;
    }

    PoiSite Named(string fallbackTag = null)
    {
        Vector3 from = _game.Survivor.WorldFeet;
        if (_args.TryGetValue("family", out string family))
            return _game.Zone.Planet.Pois.Where(s => s.Family.Id == family).OrderBy(s => _game.Zone.Places.DistanceTo(s, from)).First();
        // The start's place: the nearest standing place to the bunker's way out (its stairs face one only where one is in view); null on a world with none.
        return _game.Zone.Planet.Pois.Where(s => s.Instance != null && s != _game.Zone.StartSite).OrderBy(s => _game.Zone.Places.DistanceTo(s, _game.Bunker.Outside)).FirstOrDefault();
    }

    Vector3 Gate(PoiSite site) => _game.Zone.Planet.NearestCopy(new Vector3(site.Entrance.X + 0.5f, site.Entrance.Y, site.Entrance.Z + 0.5f), _game.Survivor.WorldFeet);

    /// <summary>Walking up to the place in view: its door ahead, the land round it. --time=noon: the sun held at its highest there (one light for an A/B).</summary>
    IEnumerable<int> PlaceApproach()
    {
        bool noon = _args.GetValueOrDefault("time") == "noon";
        Harness.TimeOfDay(_game.Zone, noon ? HighSun(_game) : Num("time", 0.36));
        _game.ClockScale = noon ? 0 : 1;
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        PoiSite site = Named();
        Vector3 gate = Gate(site);
        Int3 f = site.Instance.Layout.EntranceFacing.Vec();
        Vector3 stand = gate + new Vector3(f.X, 0f, f.Z) * 26f;
        stand.Y = _game.Zone.Grounds.Natural(stand.X, stand.Z) + 0.2f;
        foreach (int x in GoTo(site, stand)) yield return x;
        foreach (int x in _drive.LookAt(gate + Vector3.Up * 3f, 20)) yield return x;
    }

    /// <summary>
    /// A small ruin as you come on it: on foot, on its road, at a person's eye height, looking at it.
    /// --what=house, farmstead, wayside, shed, shop or street (the middle of a street of houses, looking down it);
    /// --along=metres along the road from the nearest point to the ruin; --index=which of them, nearest first.
    /// </summary>
    IEnumerable<int> RuinView()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.38));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        var planet = _game.Zone.Planet;
        string what = _args.GetValueOrDefault("what", "house");
        Vector3 from = _game.Survivor.WorldFeet;
        float Away(PlanetSurface.Infra.FlavourRuin r) => planet.NearestCopy(new Vector3((float)r.Center.X, from.Y, (float)r.Center.Z), from).DistanceTo(from);
        var ruins = planet.Infra.Ruins.Where(r => r.Route != null && r.Blast < 0.05f && r.Family.Tags.Contains(what == "street" ? "house" : what)).ToList();
        if (what == "street") ruins = ruins.Where(r => planet.Infra.Ruins.Count(o => o.Route == r.Route && o.Family.Tags.Contains("house")) >= 4).ToList();
        ruins = ruins.OrderBy(Away).ToList();
        PlanetSurface.Infra.FlavourRuin ruin = ruins[Math.Min(ruins.Count - 1, (int)Num("index", 0))];
        GD.Print($"ruin view: {ruin.Layout.Name} ({ruin.State}) at {ruin.Center}, {ruins.Count} to choose from");
        PlanetSurface.Infra.InfraRoute road = ruin.Route;
        int near = Enumerable.Range(0, road.Count).OrderBy(i => Mathf.Abs((float)Planets.Gen.Mathx.WrapDelta(road.X[i] - ruin.Center.X, planet.Width)) + Mathf.Abs((float)Planets.Gen.Mathx.WrapDelta(road.Z[i] - ruin.Center.Z, planet.Height))).First();
        int at = Math.Clamp(near + (int)(Num("along", what == "street" ? -24 : 18) / PlanetSurface.Infra.InfraNetwork.Spacing), 0, road.Count - 1);
        Vector3 stand = planet.NearestCopy(new Vector3((float)road.X[at], road.Y[at], (float)road.Z[at]), from);
        // A farmstead is seen from its own track, where the trees open out.
        if (what == "farmstead" && ruin.Drive != null)
        {
            var (px, pz, py) = ruin.Drive.PathPoint(Math.Min(ruin.Drive.PathCount - 1, (int)(Num("track", 60) / 4)));
            stand = planet.NearestCopy(new Vector3((float)ruin.Drive.CenterX + px, py, (float)ruin.Drive.CenterZ + pz), from);
        }
        stand.Y = _game.Zone.Grounds.Natural(stand.X, stand.Z) + 0.2f;
        _game.Survivor.PlaceOutside(stand.ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.Wait(600)) yield return x;
        stand = _game.Survivor.WorldFeet;
        Vector3 look = planet.NearestCopy(new Vector3((float)ruin.Center.X, ruin.OriginY + 3f, (float)ruin.Center.Z), stand);
        if (what == "street") { int o = Math.Clamp(near + 24 / 4, 0, road.Count - 1); look = planet.NearestCopy(new Vector3((float)road.X[o], road.Y[o] + 3f, (float)road.Z[o]), stand); }
        foreach (int x in _drive.LookAt(look, 20)) yield return x;
    }

    /// <summary>A room's corner: pick the fullest dressed room above ground or near the way in, the camera in one corner at eye height.</summary>
    (PlaceRoom Room, Vector3 Eye, Vector3 Look) RoomView(Place p)
    {
        string want = _args.GetValueOrDefault("roomid", "mess");
        PlaceRoom room = p.Memory.Rooms.Values.OrderByDescending(r => (r.Room.RoomId == want ? 1000 : 0) + r.Plan.Placements.Count - MathF.Abs(r.Corner.Y) * 2f).First();
        var size = new Vector3(room.Room.Width, 0f, room.Room.Depth);
        Vector3 corner = p.ToWorld(new Vector3(room.Corner.X, room.Corner.Y, room.Corner.Z));
        Vector3 eye = corner + size + new Vector3(-0.5f, 1.55f, -0.5f), middle = corner + size * 0.5f + Vector3.Up * 1.55f;
        // A dressed room's box can run into a wall. Inside a block every face is seen from behind and the
        // place reads as see-through (a gallery shot was taken from one): step back into the room.
        for (int i = 0; i < 16 && BlockInfo.Collides(p.Inst.Blocks.Get(p.CellAt(eye)).Type); i++) eye = eye.MoveToward(middle, 0.5f);
        return (room, eye, corner + size * 0.25f + Vector3.Up * 0.6f);
    }

    /// <summary>A dressed room, its age and state on it.</summary>
    IEnumerable<int> PlaceInterior()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.4));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        PoiSite site = Named();
        foreach (int x in GoTo(site, Gate(site) + Vector3.Up * 0.1f)) yield return x;
        Place p = _game.Zone.Places.PlaceOf(site);
        var (room, eye, look) = RoomView(p);
        _game.Survivor.PlaceOutside((eye + Vector3.Down * 1.55f).ToNumerics());
        foreach (int x in _drive.Wait(30)) yield return x;
        _game.Torch.Visible = true;
        foreach (int x in _drive.LookAt(look, 30)) yield return x;
        foreach (int x in _drive.Wait(60)) yield return x;
    }

    /// <summary>A creature's tell: beside a hunter when it gives itself away (grit, a shadow, a scratch).</summary>
    IEnumerable<int> PlaceTell()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.4));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        PoiSite site = Named();
        foreach (int x in GoTo(site, Gate(site) + Vector3.Up * 0.1f)) yield return x;
        Place p = _game.Zone.Places.PlaceOf(site);
        DeepSite deep = _game.Zone.Wildlife.Sites.First(s => s.Sim == p.Memory.Fauna.Sim);
        var nav = p.Nav();
        var open = nav.Reachable(p.Inst.Layout.EntranceCell);
        var hunter = deep.Sim.Creatures.Where(c => !c.Dead && c.Species.Role == Wildlife.DeepRole.Ambusher && c.Species.Tells.Length > 0)
            .OrderBy(c => c.Position.DistanceTo(new Vector3(p.Inst.Layout.EntranceCell.X, p.Inst.Layout.EntranceCell.Y, p.Inst.Layout.EntranceCell.Z)) + Mathf.Abs(c.Position.Y) * 3f).First();
        var cell = new Int3(Mathf.FloorToInt(hunter.Position.X), Mathf.FloorToInt(hunter.Position.Y), Mathf.FloorToInt(hunter.Position.Z));
        var space = _game.Zone.GetWorld3D().DirectSpaceState;
        bool Sees(Int3 c)
        {
            Vector3 eye = PlaceWalk.Feet(p, c) + Vector3.Up * 1.6f, at = deep.World(hunter.Position) + Vector3.Up * 0.3f;
            return space.IntersectRay(PhysicsRayQueryParameters3D.Create(eye, at, GalHack.Physics.Layers.World)).Count == 0;
        }
        Int3 stand = open.Where(c => new Vector2(c.X - cell.X, c.Z - cell.Z).Length() is > 2f and < 8f && Mathf.Abs(c.Y - cell.Y) <= 3)
            .OrderBy(c => Sees(c) ? 0 : 1).ThenBy(c => Mathf.Abs(new Vector2(c.X - cell.X, c.Z - cell.Z).Length() - 3f)).First();
        GD.Print($"hunter: a {hunter.Species.CommonName}, tells {string.Join(" ", hunter.Species.Tells)}, notice {hunter.Species.NoticeRadius:F0} m, at {cell}; standing at {stand}, sees it {Sees(stand)}");
        _game.Survivor.PlaceOutside(PlaceWalk.Feet(p, stand).ToNumerics());
        foreach (int x in _drive.Wait(30)) yield return x;
        _game.Torch.Visible = true;
        foreach (int x in _drive.LookAt(deep.World(hunter.Position) + Vector3.Up * 0.8f, 20)) yield return x;
        Wildlife.TellEvent? told = null;
        deep.Told += e => { if (e.Target == deep.FrameOf(_game.Local.Target)) told ??= e; };
        // STAGING: only this hunter wakes; the rest of the place is taken out of the shot.
        foreach (var c in deep.Sim.Creatures.Where(c => c != hunter)) deep.Sim.Remove(c);
        _game.Zone.Wildlife.Frozen = false;
        for (int i = 0; i < 1800 && told == null; i++)
        {
            _drive.Face(deep.World(hunter.Position) + Vector3.Up * 0.8f);
            yield return 0;
        }
        if (told is Wildlife.TellEvent t)
        {
            GD.Print($"tell: {t.Kind} from a {t.Creature?.Species.CommonName}, {deep.World(t.Position).DistanceTo(_game.Survivor.WorldFeet):F1} m off");
            Vector3 aim = t.Below.LengthSquared() > 0.01f ? (t.Position + t.Below) * 0.5f : t.Position;
            for (int i = 0; i < 14; i++)
            {
                _drive.Face(deep.World(aim));
                yield return 0;
            }
        }
        else GD.Print("no tell came");
        _game.Zone.Wildlife.Frozen = true;
    }

    /// <summary>The loot view on a place's cache, opened with E.</summary>
    IEnumerable<int> PlaceCache()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.4));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        PoiSite site = Named();
        foreach (int x in GoTo(site, Gate(site) + Vector3.Up * 0.1f)) yield return x;
        Place p = _game.Zone.Places.PlaceOf(site);
        var nav = p.Nav();
        LootCache cache = p.Inst.Caches.Where(c => !c.Secret && c.Items.Count > 0 && nav.AccessCell(c.Cell) is Int3).OrderByDescending(c => c.Items.Count).First();
        _game.Survivor.PlaceOutside(PlaceWalk.Feet(p, nav.AccessCell(cache.Cell).Value).ToNumerics());
        foreach (int x in _drive.Wait(30)) yield return x;
        foreach (int x in _drive.LookAt(p.WorldOf(cache.Cell, 0.4f), 10)) yield return x;
        foreach (int x in _drive.Tap(Key.E)) yield return x;
        foreach (int x in _drive.Wait(20)) yield return x;
    }

    /// <summary>A settlement with its people about.</summary>
    IEnumerable<int> TownView()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.38));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        Vector3 from = _game.Survivor.WorldFeet;
        PoiSite site = _game.Zone.Planet.Pois.Where(s => s.Instance?.Townsfolk != null).OrderBy(s => _game.Zone.Places.DistanceTo(s, from)).First();
        foreach (int x in GoTo(site, Gate(site) + Vector3.Up * 0.1f)) yield return x;
        Place p = _game.Zone.Places.PlaceOf(site);
        foreach (int x in _drive.Wait(600)) yield return x;
        // A street with people on it: the one with most others near, seen from a few metres off along the way they stand.
        var people = p.Memory.Town.People.Where(q => !q.Dead && !p.Roofed(p.ToWorld(q.Pos) + Vector3.Up * 0.1f)).ToList();
        var busy = people.Where(q => p.Inst.Layout.Modules.Any(m => m.Kind == ModuleKind.Outdoor) || true).OrderByDescending(q => people.Count(o => o.Pos.DistanceTo(q.Pos) < 12f)).First();
        Vector3 at = p.ToWorld(busy.Pos);
        var space = _game.Zone.GetWorld3D().DirectSpaceState;
        int Seen(Vector3 eye) => people.Count(o => space.IntersectRay(PhysicsRayQueryParameters3D.Create(eye, p.ToWorld(o.Pos) + Vector3.Up * 1.2f, GalHack.Physics.Layers.World | GalHack.Physics.Layers.Hull)).Count == 0 && p.ToWorld(o.Pos).DistanceTo(eye) < 30f);
        Vector3 best = at + Vector3.Back * 6f;
        int most = -1;
        for (float r = 5f; r <= 15f; r += 2.5f)
            for (int a = 0; a < 16; a++)
            {
                Vector3 c = at + new Vector3(MathF.Cos(a * MathF.Tau / 16f), 0f, MathF.Sin(a * MathF.Tau / 16f)) * r;
                c.Y = _game.Zone.Grounds.Natural(c.X, c.Z) + 1.65f;
                int n = Seen(c);
                if (n > most) { most = n; best = c; }
            }
        _game.Visor.Visible = false;
        _game.FixedCamera = new Transform3D(Basis.LookingAt(at + Vector3.Up * 1.1f - best, Vector3.Up), best);
        GD.Print($"seeing {most} of {people.Count} people");
        foreach (int x in _drive.Wait(30)) yield return x;
    }

    /// <summary>Salvaging a wreck: the tool at work on its hull, a piece coming away.</summary>
    IEnumerable<int> Salvage()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.36));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        Vector3 from = _game.Survivor.WorldFeet;
        PoiSite site = _game.Zone.Planet.Pois.Where(s => s.Family.Tier == PoiTier.Wreck || s.Family.Tags.Contains("wreck") || s.Family.Tags.Contains("ship") || s.Family.Id == "abandoned_spaceport").OrderBy(s => _game.Zone.Places.DistanceTo(s, from)).First();
        GD.Print($"salvaging {site.Name}");
        Vector3 gate = Gate(site);
        foreach (int x in GoTo(site, gate + Vector3.Up * 0.2f)) yield return x;
        Place p = _game.Zone.Places.PlaceOf(site);
        // The nearest block of its hull at chest height, from where you stand.
        Int3 here = p.CellAt(_game.Survivor.WorldFeet);
        var (cell, block) = p.Inst.Blocks.Blocks().Where(b => b.Block.Type == BlockType.Cube && _game.Zone.Places.Yield(b.Block) != null && b.Cell.Y >= here.Y && b.Cell.Y <= here.Y + 2)
            .OrderBy(b => b.Cell.Manhattan(here)).First();
        Vector3 at = p.WorldOf(cell);
        Vector3 back = (_game.Survivor.WorldFeet - at) with { Y = 0f };
        Vector3 stand = at + (back.LengthSquared() > 0.1f ? back.Normalized() : Vector3.Back) * 2.6f;
        stand.Y = _game.Survivor.WorldFeet.Y;
        foreach (int x in _drive.WalkTo(stand, 0.6f, 10f, sprint: false, dig: false, hop: false)) yield return x;
        foreach (int x in Play.Tool(Slice.Player.ToolMode.Gather)) yield return x;
        foreach (int x in _drive.HoldPrimary(at, 200)) yield return x;
        _game.Controls.Primary = true;
        foreach (int x in _drive.LookAt(at, 6)) yield return x;
    }

    /// <summary>The chamber close up, from a shallow angle along the floor: the lockers on the wall, the pods with their numbers.</summary>
    IEnumerable<int> BunkerClose()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.3));
        Slice.Start.Bunker b = _game.Bunker;
        foreach (int x in _drive.WalkTo(b.RoomCentre + Vector3.Back * 0.2f, 0.5f, 10f)) yield return x;
        string what = _args.GetValueOrDefault("at", "lockers");
        float podX = (b.Pods.FirstOrDefault(p => p.Open) ?? b.Pods[0]).Cell.X * PlanetSurface.Poi.BuriedPlan.Cell; // "corner": inside the open pod, at its back corner
        Vector3 eye = what switch
        {
            "pods" => b.At(new Vector3(0.4f, 1.2f, -0.2f)),
            "floor" => b.At(new Vector3(2.6f, 0.42f, -1.8f)),
            "corner" => b.At(new Vector3(podX - 0.25f, 1.9f, 1.6f)),
            _ => b.At(new Vector3(-2.2f, 1.5f, -1.9f)),
        };
        Vector3 look = what switch
        {
            "pods" => b.At(new Vector3(1.0f, 1.5f, 2f)),
            "floor" => b.At(new Vector3(-2f, 0.3f, 1.4f)),
            "corner" => b.At(new Vector3(podX + 0.41f, 1.1f, 2.38f)),
            _ => b.At(new Vector3(3.1f, 1.2f, -0.2f)),
        };
        _game.FixedCamera = new Transform3D(Basis.LookingAt(look - eye, Vector3.Up), eye);
        foreach (int x in _drive.Wait(30)) yield return x;
    }

    /// <summary>
    /// The owner's spot (15 Dec): standing in their own pod, its lid opened with F, the Sleeper tool in hand, the crosshair on the
    /// pod's back wall from inside; the readout printed.
    /// </summary>
    IEnumerable<int> PodAim()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.3));
        if (!Pod.Open) foreach (int x in _drive.Tap(Key.F)) yield return x;
        foreach (int x in Play.Tool(Slice.Player.ToolMode.Gather)) yield return x;
        Vector3 back = _game.Bunker.At(new Vector3(Pod.Cell.X * PlanetSurface.Poi.BuriedPlan.Cell, PlanetSurface.Poi.BuriedPlan.Floor + 1.4f, PlanetSurface.Poi.BuriedPlan.PodZ * PlanetSurface.Poi.BuriedPlan.Cell + 0.38f));
        foreach (int x in _drive.LookAt(back, 30)) yield return x;
        GD.Print($"podaim: {(Pod.Open ? "open" : "shut")} pod {Pod.Slot + 1}, feet {Pod.Stand.DistanceTo(_game.Survivor.WorldFeet):F2} m from its stand; the readout \"{_game.Tool.TargetLabel}\", {_game.Visor.BlockHealth() ?? "no health"}");
    }

    /// <summary>
    /// T1.13: the bunker from outside, in daylight and its world's own weather: the ground round its chamber and its way out, from off
    /// the front quarter of its way out (--side, --back, --up: metres across, out, and up from the higher of the ground there and the way out; 16, 28 and 6).
    /// </summary>
    IEnumerable<int> BunkerGround()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.4));
        _game.Visor.Visible = false;
        Slice.Start.Bunker b = _game.Bunker;
        Vector3 look = b.At(new Vector3(0f, b.Steps * 1f + 0.5f, -5f));
        Vector3 stand = b.At(new Vector3((float)Num("side", 16), 0f, -(float)Num("back", 28)));
        for (int i = 0; i < 1800 && !(_game.Zone.Streamer.ReadyAround(b.Outside, 1, true) && _game.Zone.Streamer.ReadyAround(stand, 1, true)); i++) yield return 0;
        foreach (int x in _drive.Wait(240)) yield return x;
        Vector3 eye = new Vector3(stand.X, MathF.Max(_game.Zone.Grounds.Natural(stand.X, stand.Z), b.Outside.Y) + (float)Num("up", 6), stand.Z);
        _game.FixedCamera = new Transform3D(Basis.LookingAt(look - eye, Vector3.Up), eye);
        GD.Print($"bunkerground: {_game.World}; the way out at {b.Outside}, heading {b.Heading:F2}, {b.Steps} steps");
        foreach (int x in _drive.Wait(90)) yield return x;
    }

    /// <summary>
    /// Issue 657: a standing eye inside the bunker, on its floor 3 to 6 m off the worst water standing in the open room or stairwell
    /// (StartTest.WaterOver) and looking at it; with water only over the roof (in its earth), from the top step looking at that; with
    /// none, from the room's back corner out of the door. --eye=x,y,z and --look=x,y,z (the bunker's own frame, as printed) pin the
    /// framing, so a fix's after shot on the same seed is framed the same.
    /// </summary>
    IEnumerable<int> BunkerWaterView()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.35));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        Slice.Start.Bunker b = _game.Bunker;
        for (int i = 0; i < 1800 && !StartTest.FarDrawnOver(_game); i++) yield return 0;
        foreach (int x in _drive.Wait(120)) yield return x;
        if (!StartTest.FarDrawnOver(_game)) GD.Print("(bunkerwater: the finest far chunks never came in over the bunker)");
        var wet = StartTest.WaterOver(_game);
        Vector3 Local(Vector3 w) => GalHack.Physics.MathX.Unrotate(GalHack.Physics.MathX.Yaw(b.Heading), w.ToNumerics() - b.Origin).ToGodot();
        Vector3? Pinned(string key) => _args.TryGetValue(key, out string s) && s.Split(',') is { Length: 3 } v
            ? b.At(new Vector3(float.Parse(v[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(v[1], System.Globalization.CultureInfo.InvariantCulture), float.Parse(v[2], System.Globalization.CultureInfo.InvariantCulture))) : null;
        Vector3 eye = b.At(new Vector3(-2.6f, 2.1f, 1.6f)), look = b.At(new Vector3(-0.5f, 2.5f, -6f));
        if (wet.Count > 0)
        {
            // What stands in the open room or stairwell (under 3 m over its floor) first: higher is over the roof, in the earth.
            var worst = wet.OrderBy(w => w.Over > 3f).ThenByDescending(w => w.Over).First();
            look = worst.Floor + Vector3.Up * worst.Over;
            Vector3 stand = worst.Over > 3f ? b.StairTop : b.Floors().Where(f => new Vector2(f.X - worst.Floor.X, f.Z - worst.Floor.Z).Length() is >= 3f and <= 6f).OrderBy(f => f.Y).FirstOrDefault(worst.Floor);
            eye = stand + Vector3.Up * Slice.Player.Survivor.EyeHeight;
            GD.Print($"(bunkerwater: {wet.Count} points wet; the worst {worst.Water} {worst.Over:F2} m over the floor at {worst.Floor})");
        }
        else GD.Print("(bunkerwater: no water over the bunker's floor)");
        eye = Pinned("eye") ?? eye;
        look = Pinned("look") ?? look;
        Vector3 le = Local(eye), ll = Local(look);
        GD.Print(FormattableString.Invariant($"(bunkerwater framing: --eye={le.X:F2},{le.Y:F2},{le.Z:F2} --look={ll.X:F2},{ll.Y:F2},{ll.Z:F2}; bunker at {b.Origin}, {b.Steps} steps)"));
        _game.FixedCamera = new Transform3D(Basis.LookingAt(look - eye, Vector3.Up), eye);
        foreach (int x in _drive.Wait(30)) yield return x;
    }
}
