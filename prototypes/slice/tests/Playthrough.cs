using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Planets.Gen;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Items;
using Slice.Places;
using Slice.Surface;
using Slice.Ui;
using Slice.Vessels;
using Wildlife;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// A player's hands on the loop, step by step: everything goes through the game's own inputs
/// (look, walk, keys, the mouse on the Tab menu), never a teleport or a grant. Each routine is an
/// iterator yielding once per physics tick. Shared by the real-player test and the screenshots.
/// </summary>
public sealed class Playthrough
{
    public readonly Game.Game Game;
    public readonly Driver Drive;
    public Action<string> Log;

    /// <summary>The last line logged (a watchdog says where a run stopped).</summary>
    public volatile string LastLog;

    public Playthrough(Game.Game game)
    {
        Game = game;
        Drive = new Driver(game);
        Log = s => { LastLog = s; GD.Print("  " + s); };
    }

    Controls Controls => Game.Controls;
    PlayerInventory Pack => Game.Pack;

    // ---- Waiting -----------------------------------------------------------------------------

    public IEnumerable<int> WaitFor(Func<bool> done, float seconds)
    {
        int ticks = (int)(seconds * 60);
        for (int i = 0; i < ticks && !done(); i++) yield return 0;
    }

    // ---- The menu ----------------------------------------------------------------------------

    public IEnumerable<int> OpenMenu(MenuTab tab)
    {
        if (!Game.Menu.IsOpen) foreach (int x in Drive.Tap(Key.Tab)) yield return x;
        foreach (int x in Drive.Wait(1)) yield return x;
        if (Game.Menu.Tab != tab) foreach (int x in Drive.ClickWidget($"tab:{tab.ToString().ToLowerInvariant()}")) yield return x;
    }

    public IEnumerable<int> CloseMenu()
    {
        if (Game.Menu.IsOpen) foreach (int x in Drive.Tap(Key.Tab)) yield return x;
        foreach (int x in Drive.Wait(1)) yield return x;
    }

    /// <summary>Clicks a widget that may be on a later page of a list, paging with a button until it shows.</summary>
    public IEnumerable<int> ClickPaged(string id, string next, int pages = 12)
    {
        foreach (int x in Drive.Wait(1)) yield return x;
        for (int p = 0; p < pages && Game.Menu.RectOf(id) == null; p++)
        {
            if (Game.Menu.RectOf(next) == null) break;
            foreach (int x in Drive.ClickWidget(next)) yield return x;
        }
        foreach (int x in Drive.ClickWidget(id)) yield return x;
    }

    /// <summary>Pages a list back to its start.</summary>
    public IEnumerable<int> PageToStart(string up, int pages = 12)
    {
        for (int p = 0; p < pages; p++)
        {
            foreach (int x in Drive.Wait(1)) yield return x;
            if (Game.Menu.RectOf(up) is not Rect2) yield break;
            int before = Game.Menu.Root.Gui.Rects.Count;
            foreach (int x in Drive.ClickWidget(up)) yield return x;
        }
    }

    /// <summary>The first thing anyone does: Tab, the suit fabricator's free Sleeper tool, dragged onto toolbar slot 1 and in hand.</summary>
    public IEnumerable<int> MakeTool()
    {
        foreach (int x in OpenMenu(MenuTab.You)) yield return x;
        foreach (int x in Order("fab", "sleeper-tool", 1)) yield return x;
        foreach (int x in WaitFor(() => Pack["sleeper-tool"] > 0, 15)) yield return x;
        foreach (int x in ToToolbar("sleeper-tool", 0)) yield return x;
        foreach (int x in CloseMenu()) yield return x;
        foreach (int x in Select(0)) yield return x;
        foreach (int x in Drive.Wait(2)) yield return x;
    }

    /// <summary>
    /// The start, as a player plays it: wake empty-handed in the cryopod, make the Sleeper tool
    /// (free, Tab, YOU), F opens the pod, step out, E on the locker and TAKE ALL, up the stairwell to
    /// the surface, 50 m away, back down into the bunker, and out again.
    /// </summary>
    public IEnumerable<int> WakeAndLeave(Action<bool, string> check, string label = "")
    {
        Slice.Start.Bunker b = Game.Bunker;
        foreach (int x in Wake(check, label)) yield return x;
        double start = Game.Stats.Seconds;
        int jumps = Drive.StairJumps;
        foreach (int x in Drive.ClimbOut(b)) yield return x;
        foreach (int x in WaitFor(() => Game.Survivor.Body.OnFloor, 3)) yield return x;
        GD.Print($"  (out: feet {Game.Survivor.WorldFeet}, the way out ends at {b.Outside}, ground there {Game.Zone.Grounds.Natural(b.Outside.X, b.Outside.Z):F2}, top step {b.StairTop})");
        check(Drive.OnSurface && Game.Survivor.WorldFeet.DistanceTo(b.Outside) < 2f && Game.Survivor.Body.OnFloor,
            $"{label}up the stairwell's {b.Steps} steps to the surface on foot ({Game.Stats.Seconds - start:F0} s)");
        // Away a step at a time over ground that is really there (caves, crevasses and lava the
        // map doesn't show are probed for), never far above or below the way out, as far from it
        // as each step allows; breadcrumbs on the way, to come back the way you went.
        var crumbs = new List<Vector3>();
        Vector3 away = b.Outside;
        // First along a way the site was chosen for (walkable 60 m), toward the place in view if one goes that way.
        if (b.Ways.Count > 0)
        {
            Vector3 toward = b.Landmark is Vector3 lm ? lm - b.Outside : b.Outside - b.StairTop;
            toward.Y = 0f;
            Vector3 way = b.Ways.OrderByDescending(w => w.Dot(toward.Normalized())).First();
            // To the ground out there, not a point in the air level with the way out: the walker
            // jets up toward a target well above it.
            Vector3 end = b.Outside + way * 56f;
            foreach (int x in Drive.WalkTo(Game.Zone.Grounds.NaturalAt(end.X, end.Z), 2f, 60f, sprint: false, dig: false))
            {
                if (crumbs.Count == 0 || crumbs[^1].DistanceTo(Game.Survivor.WorldFeet) > 3f) crumbs.Add(Game.Survivor.WorldFeet);
                yield return x;
            }
        }
        for (int step = 0; step < 40; step++)
        {
            Vector3 here = Game.Survivor.WorldFeet;
            if (new Vector2(here.X - b.Outside.X, here.Z - b.Outside.Z).Length() >= 53f) break;
            Vector3? next = null;
            float bestScore = float.MinValue;
            for (int k = 0; k < 24; k++)
            {
                float ang = k * MathF.Tau / 24f;
                Vector3 p = here + new Vector3(MathF.Cos(ang), 0f, MathF.Sin(ang)) * 4f;
                var probe = PhysicsRayQueryParameters3D.Create(new Vector3(p.X, here.Y + 20f, p.Z), new Vector3(p.X, here.Y - 20f, p.Z), GalHack.Physics.Layers.World);
                var hit = Game.Zone.GetWorld3D().DirectSpaceState.IntersectRay(probe);
                if (hit.Count == 0) continue;
                float h = ((Vector3)hit["position"]).Y;
                if (h < 1.5f || MathF.Abs(h - b.Outside.Y) > 14f || MathF.Abs(h - here.Y) > 2.4f || b.Over(p, 3f)) continue;
                // Not at the lip of a drop: the ground a few metres on is there and not far below.
                Vector3 on = p + new Vector3(MathF.Cos(ang), 0f, MathF.Sin(ang)) * 3f;
                var lip = Game.Zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(new Vector3(on.X, h + 20f, on.Z), new Vector3(on.X, h - 20f, on.Z), GalHack.Physics.Layers.World));
                if (lip.Count == 0 || ((Vector3)lip["position"]).Y < h - 2.5f) continue;
                float score = new Vector2(p.X - b.Outside.X, p.Z - b.Outside.Z).Length();
                if (score > bestScore) { bestScore = score; next = new Vector3(p.X, h, p.Z); }
            }
            if (next is not Vector3 n) break;
            crumbs.Add(here);
            away = n;
            foreach (int x in Drive.WalkTo(n, 0.8f, 10f, sprint: false, dig: false)) yield return x;
        }
        // Boxed in by the ground's shape short of 50 m: on the gentlest straight line out from there.
        Vector3 there = Game.Survivor.WorldFeet;
        if (new Vector2(there.X - b.Outside.X, there.Z - b.Outside.Z).Length() < 52f)
        {
            Vector3 dir = there - b.Outside;
            dir.Y = 0f;
            Vector3 far = AwayFrom(there, dir.LengthSquared() > 1f ? dir : b.Outside - b.StairTop, 56f - new Vector2(there.X - b.Outside.X, there.Z - b.Outside.Z).Length());
            foreach (int x in Drive.WalkTo(far, 2f, 60f, dig: false))
            {
                if (crumbs.Count == 0 || crumbs[^1].DistanceTo(Game.Survivor.WorldFeet) > 3f) crumbs.Add(Game.Survivor.WorldFeet);
                if (new Vector2(Game.Survivor.WorldFeet.X - b.Outside.X, Game.Survivor.WorldFeet.Z - b.Outside.Z).Length() >= 52f) break;
                yield return x;
            }
            Controls.ReleaseAll();
        }
        Vector3 f = Game.Survivor.WorldFeet;
        float gone = new Vector2(f.X - b.Outside.X, f.Z - b.Outside.Z).Length();
        if (gone < 50f) GD.Print($"  (walking away: from {b.Outside} toward {away}, stopped at {f}, on floor {Game.Survivor.Body.OnFloor}, the ground there {Game.Zone.Grounds.Natural(f.X, f.Z):F1}, inside the bunker {b.Below(f, Game.Zone)})");
        check(gone >= 50f, $"{label}and walks {gone:F0} m away from it (feet {f.Y - Game.Zone.Grounds.Natural(f.X, f.Z):+0.0;-0.0} m from the ground)");
        bool told = false;
        for (int i = crumbs.Count - 1; i >= 0; i--)
            foreach (int x in Drive.WalkTo(crumbs[i], 1.0f, 20f, sprint: false, dig: false))
            {
                if (!told && Game.Survivor.WorldFeet.Y < crumbs[i].Y - 4f)
                {
                    told = true;
                    GD.Print($"  (coming back: dropped below the way out at crumb {i} of {crumbs.Count} ({crumbs[i]}): feet {Game.Survivor.WorldFeet}; the way out's last crumbs {string.Join(" ", crumbs.Take(4))})");
                }
                yield return x;
            }
        foreach (int x in Drive.WalkTo(b.Outside, 0.8f, 90f, dig: false)) yield return x;
        foreach (int x in Drive.ClimbIn(b)) yield return x;
        foreach (int x in WaitFor(() => Game.Survivor.Body.OnFloor, 3)) yield return x;
        check(Game.Survivor.WorldFeet.DistanceTo(Game.PodOf(Game.Local).Front) < 1.0f, $"{label}back down the stairs into the chamber");
        foreach (int x in Drive.ClimbOut(b)) yield return x;
        foreach (int x in WaitFor(() => Game.Survivor.Body.OnFloor, 3)) yield return x;
        check(Drive.OnSurface && Game.Survivor.WorldFeet.DistanceTo(b.Outside) < 2f, $"{label}and out again, with no snag");
        check(Drive.StairJumps == jumps, $"{label}up and down the stairs and through the way out at a walk: no jump, no jetpack ({Drive.StairJumps - jumps} needed)");
    }

    /// <summary>The first minute, in the chamber: wake empty-handed in the cryopod, make the Sleeper tool (free, Tab, YOU), F opens the pod, step out, E on the locker and TAKE ALL.</summary>
    public IEnumerable<int> Wake(Action<bool, string> check, string label = "")
    {
        Slice.Start.CryoPod pod = Game.PodOf(Game.Local);
        Vector3 feet = Game.Survivor.WorldFeet;
        float under = Game.Zone.Grounds.Natural(feet.X, feet.Z) - feet.Y;
        check(Game.Phase == Phase.Playing && !pod.Open && feet.DistanceTo(pod.Stand) < 0.6f,
            $"{label}wakes in the cryopod, its lid shut, {under:F1} m under the ground");
        check(Pack.Storage.IsEmpty && Pack.Hand == HandKind.Empty && Game.ToolHint != null, $"{label}empty-handed, the visor saying: {Game.ToolHint}");
        foreach (int x in MakeTool()) yield return x;
        check(Pack.Grid[0].Item == "sleeper-tool" && Pack.Hand == HandKind.Tool && Game.ToolHint == null, $"{label}Tab: the suit fabricator makes the Sleeper tool, free; dragged to the toolbar, it is in hand and the hint is gone");
        foreach (int x in Drive.Tap(Key.F)) yield return x;
        foreach (int x in WaitFor(() => pod.Open, 3)) yield return x; // (its lid swings out and slides round, under 2 s)
        check(pod.Open, $"{label}F opens the cryopod");
        foreach (int x in Drive.WalkTo(pod.Front, 0.3f, 10f)) yield return x;
        foreach (int x in WaitFor(() => !Game.Survivor.Easing && Game.Survivor.Body.OnFloor, 3)) yield return x; // (eased out, then on their feet)
        check(Game.Survivor.WorldFeet.DistanceTo(pod.Stand) > 0.7f && Game.Survivor.Body.OnFloor,
            $"{label}and the sleeper steps out into the chamber ({Game.Survivor.WorldFeet.DistanceTo(pod.Stand):F2} m from its stand, easing {Game.Survivor.Easing}, on the floor {Game.Survivor.Body.OnFloor}, held {Game.Survivor.HeldIn != null})");

        Slice.Vessels.Vessel ruin = Game.Bunker.Ruin;
        GalHack.Structures.Int3 lockerAt = Slice.Start.Bunker.LockerOf(pod);
        Slice.Vessels.LockerHold locker = ruin.Hold(lockerAt);
        foreach (int x in OpenLocker(pod)) yield return x;
        check(Game.Opened?.Grid == locker?.Grid && locker != null && ruin.OwnerOf(lockerAt) == Game.Local.Id && Game.Menu.IsOpen && Game.Menu.Tab == MenuTab.You
              && ruin.Structure.TryGet(lockerAt, out GalHack.Structures.Block shut) && !shut.Open,
            $"{label}E on their pod's locker on the side wall, theirs, opens its contents beside the bag, its door shut");
        foreach (int x in Drive.ClickWidget("box:take-all")) yield return x;
        var kit = Game.Zone.Data.Rules.Materials.StartKit;
        check(locker.Storage.IsEmpty && kit.All(kv => Pack[kv.Key] >= kv.Value),
            $"{label}TAKE ALL moves the kit into the bag: {string.Join(", ", kit.Select(kv => $"{Pack[kv.Key]} {kv.Key}"))}");
        foreach (int x in CloseMenu()) yield return x;
    }

    /// <summary>
    /// One of the bunker's doors (its way out's, unless told which doorway's) by hand from either side, as a player works it: it opens as
    /// they come up, E shuts it, E opens it again and they go through, and it shuts behind them as they walk on; from the cryopods' room
    /// first, then back in from what is across it (root-fix T7.18).
    /// </summary>
    public IEnumerable<int> DoorBothSides(Action<bool, string> check, string label = "", PlanetSurface.Poi.BuriedPlan.Doorway? which = null)
    {
        Slice.Start.Bunker b = Game.Bunker;
        var d = which ?? PlanetSurface.Poi.BuriedPlan.Out;
        bool stairs = d == PlanetSurface.Poi.BuriedPlan.Out;
        GalHack.Structures.Int3 door = b.DoorIn(d);
        // Across it: near it and out of its range, up the stairs or in the side room's back corner by this doorway's wall.
        Vector3 before = b.Beside(d, -2f), across = stairs ? b.OnStep(1) : b.Beside(d, 2f),
            on = stairs ? b.OnStep(Math.Min(4, b.Steps)) : b.At(new Vector3(d.X + 3 * Math.Sign(d.X), PlanetSurface.Poi.BuriedPlan.Floor, 2f));
        bool Open() => Slice.Vessels.BlockDoors.IsOpen(b.Ruin, door);
        var did = new List<string>();
        bool right = true;
        foreach (bool from in new[] { true, false })
        {
            foreach (int x in Drive.Follow(new[] { from ? before : across }, "to the door")) yield return x;
            foreach (int x in WaitFor(Open, 2)) yield return x;
            bool came = Open();
            foreach (int x in Drive.LookAt(b.Beside(d, 0f) + Vector3.Up, 10)) yield return x;
            foreach (int x in Drive.Tap(Key.E)) yield return x;
            foreach (int x in WaitFor(() => !Open(), 2)) yield return x;
            foreach (int x in Drive.Wait(30)) yield return x;
            bool shut = !Open();
            foreach (int x in Drive.Tap(Key.E)) yield return x;
            foreach (int x in WaitFor(Open, 2)) yield return x;
            bool opened = Open();
            Vector3 far = from ? on : Game.PodOf(Game.Local).Front;
            foreach (int x in Drive.Follow(new[] { from ? across : before }, "through the door")) yield return x;
            foreach (int x in Drive.Follow(new[] { far }, "on from the door")) yield return x;
            bool through = Game.Survivor.WorldFeet.DistanceTo(far) < 1.2f;
            foreach (int x in WaitFor(() => !Open(), 3)) yield return x;
            bool behind = !Open();
            right &= came && shut && opened && through && behind;
            did.Add($"from {(from ? "the pods' room" : stairs ? "the stairs" : "the room across it")}: {(came ? "opens" : "stays shut")} as they come up, E {(shut ? "shuts it" : "leaves it open")}, E {(opened ? "opens it again" : "doesn't open it")}, {(through ? "through" : "not through")}, {(behind ? "shut" : "left open")} behind them");
        }
        check(right, $"{label}the bunker's door {(stairs ? "to its stairs" : d == PlanetSurface.Poi.BuriedPlan.ToGenerator ? "to its generator's room" : "to its bunks' room")} opens by hand from either side after it has shut, its power {(b.Ruin.Powered ? "on" : "off")} ({string.Join("; ", did)})");
    }

    /// <summary>From before a bunker's pod to its locker on the side wall, and E on it.</summary>
    public IEnumerable<int> OpenLocker(Slice.Start.CryoPod pod)
    {
        Slice.Vessels.Vessel ruin = Game.Bunker.Ruin;
        GalHack.Structures.Int3 lockerAt = Slice.Start.Bunker.LockerOf(pod);
        foreach (int x in Drive.WalkTo(TestRows.LockerStand(ruin, lockerAt), 0.4f, 15f)) yield return x;
        foreach (int x in Drive.LookAt(TestRows.LockerDoor(ruin, lockerAt), 8)) yield return x;
        foreach (int x in Drive.Tap(Key.E)) yield return x;
        foreach (int x in Drive.Wait(2)) yield return x;
    }

    /// <summary>
    /// Where a person can walk from a point: a flood over the ground on a 3 m grid, out to a radius,
    /// over dry ground no steeper than 38 degrees and with no drop beside it. Each cell knows the
    /// one it was reached from, so a way to any of them can be read back.
    /// </summary>
    public Dictionary<(int X, int Z), (int X, int Z)> WalkableFrom(Vector3 from, float radius = 300f)
    {
        const float Step = 3f, Climb = 2.3f;
        SurfaceZone zone = Game.Zone;
        Vector3 At((int X, int Z) c) => new(from.X + c.X * Step, 0f, from.Z + c.Z * Step);
        bool Standable(Vector3 p, float h)
        {
            if (h < 1.5f || (Game.Bunker?.Over(p, 3f) ?? false)) return false;
            if (zone.Planet.Source.WaterSurfaceAt(Planets.Gen.Mathx.WrapX(p.X, zone.Planet.Width), Planets.Gen.Mathx.Wrap(p.Z, zone.Planet.Height), out float surface) && surface - h > 0.5f) return false;
            foreach (var (dx, dz) in new[] { (Step, 0f), (-Step, 0f), (0f, Step), (0f, -Step) })
                if (MathF.Abs(zone.Grounds.Natural(p.X + dx, p.Z + dz) - h) > Climb) return false;
            return true;
        }
        var from0 = (0, 0);
        var came = new Dictionary<(int X, int Z), (int X, int Z)> { [from0] = from0 };
        var open = new Queue<(int X, int Z)>();
        open.Enqueue(from0);
        while (open.Count > 0)
        {
            var c = open.Dequeue();
            float h = zone.Grounds.Natural(At(c).X, At(c).Z);
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1) })
            {
                var n = (X: c.X + dx, Z: c.Z + dz);
                if (came.ContainsKey(n) || new Vector2(n.X, n.Z).Length() * Step > radius) continue;
                Vector3 p = At(n);
                float nh = zone.Grounds.Natural(p.X, p.Z);
                if (MathF.Abs(nh - h) > Climb * (dx != 0 && dz != 0 ? 1.4f : 1f) || !Standable(p, nh)) continue;
                came[n] = c;
                open.Enqueue(n);
            }
        }
        return came;
    }

    /// <summary>The way on foot from a flood's start to within a distance of a point: its waypoints on the ground, or null if it doesn't reach there.</summary>
    public List<Vector3> WayTo(Dictionary<(int X, int Z), (int X, int Z)> came, Vector3 from, Vector3 to, float within)
    {
        const float Step = 3f;
        (int X, int Z)? best = null;
        float bestDistance = within;
        foreach (var c in came.Keys)
        {
            float d = new Vector2(from.X + c.X * Step - to.X, from.Z + c.Z * Step - to.Z).Length();
            if (d < bestDistance) { bestDistance = d; best = c; }
        }
        if (best is not (int X, int Z) cell) return null;
        var way = new List<Vector3>();
        for (var c = cell; c != came[c]; c = came[c]) way.Add(Game.Zone.Grounds.NaturalAt(from.X + c.X * Step, from.Z + c.Z * Step));
        way.Reverse();
        return way;
    }

    /// <summary>A point a walk away over dry, gentle ground: the way you face first, then round from it.</summary>
    public Vector3 AwayFrom(Vector3 from, Vector3 facing, float distance)
    {
        facing.Y = 0f;
        float a0 = MathF.Atan2(facing.Z, facing.X), bestScore = float.MaxValue;
        Vector3 best = from + facing.Normalized() * distance;
        for (int i = 0; i < 32; i++)
        {
            float a = a0 + (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * MathF.Tau / 32f;
            var dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            // The real ground (the terrain's own collision: caves, crevasses and ice the map
            // doesn't show), probed from well above: gentle all the way, never far below or above
            // where you start, so the way back is the way you went.
            float start = from.Y, worst = 0f, last = start;
            bool wet = false;
            for (float d = 2f; d <= distance + 4f; d += 2f)
            {
                Vector3 p = from + dir * d;
                var probe = PhysicsRayQueryParameters3D.Create(new Vector3(p.X, start + 40f, p.Z), new Vector3(p.X, start - 40f, p.Z), GalHack.Physics.Layers.World);
                var hit = Game.Zone.GetWorld3D().DirectSpaceState.IntersectRay(probe);
                float h = hit.Count > 0 ? ((Vector3)hit["position"]).Y : start - 40f;
                wet |= h < 1.5f || hit.Count == 0 || MathF.Abs(h - start) > 4f;
                // Not back over the bunker: its stairwell is a trench.
                if (Game.Bunker != null && Game.Bunker.Over(p, 3f)) wet = true;
                worst = MathF.Max(worst, MathF.Abs(h - last) / 2f);
                last = h;
            }
            float score = (wet ? 100f : 0f) + (worst > 0.45f ? 50f : 0f) + worst + i * 0.01f;
            if (score < bestScore) { bestScore = score; best = from + dir * distance; }
        }
        return best;
    }

    /// <summary>
    /// Clicks a widget on an in-world screen as a player does: look at the screen (a cursor
    /// appears where you aim), page with its arrow until the widget shows, aim at it and click.
    /// </summary>
    public IEnumerable<int> ScreenClick(MachineScreens.Mounted m, string id, string next = null, int pages = 12)
    {
        for (int i = 0; i < 8 && m.Panel.RectOf(id) == null && (next == null || m.Panel.RectOf(next) == null); i++)
        {
            Drive.Face(m.Screen.GlobalPosition + Vector3.Up * (i % 2 == 0 ? 0.01f : -0.01f));
            yield return 0;
        }
        for (int p = 0; p < pages && m.Panel.RectOf(id) == null && next != null && m.Panel.RectOf(next) != null; p++)
            foreach (int x in ScreenPress(m, next)) yield return x;
        foreach (int x in ScreenPress(m, id)) yield return x;
    }

    IEnumerable<int> ScreenPress(MachineScreens.Mounted m, string id)
    {
        if (MachineScreens.WidgetPoint(m, id) is not Vector3 at)
        {
            Log($"(no '{id}' on the screen: {string.Join(", ", m.Panel.WidgetIds.Take(12))})");
            yield break;
        }
        foreach (int x in Drive.LookAt(at, 5)) yield return x;
        if (Game.MachineScreens.Pointer.Target != m.Screen) Log($"(aiming at '{id}' on the screen, the cursor is on {Game.MachineScreens.Pointer.Target?.Name ?? "nothing"}; {Game.Survivor.WorldEye().DistanceTo(at):F1} m away)");
        Controls.PrimaryPressed = true;
        Controls.Primary = true;
        yield return 0;
        Controls.Primary = false;
        Controls.PrimaryReleased = true;
        yield return 0;
        yield return 0;
    }

    /// <summary>The bag slot holding an item, or -1.</summary>
    public int BagSlotOf(string itemId)
    {
        Pack.Grid.Reconcile();
        for (int i = PlayerInventory.ToolbarSlots; i < Pack.Grid.Count; i++)
            if (Pack.Grid[i].Item == itemId) return i;
        return -1;
    }

    /// <summary>SETUP SHORTCUT (printed): generator fuel put straight into a structure's storage, enough for a long flight.</summary>
    public static void Fuel(Vessel v, int cells = 100)
    {
        int n = v.Storage.Add("energy-cell", cells);
        GD.Print($"  (setup: {n} energy cells into the {v.Name}'s storage for its generator)");
    }

    /// <summary>A stack from the bag into a structure's core storage, as a double-click on it does with that storage open (fuel for its generators).</summary>
    public int StoreInto(Vessel v, string itemId)
    {
        int slot = BagSlotOf(itemId);
        return slot < 0 ? 0 : ItemGrid.QuickMove(Pack.Grid, slot, v.StorageGrid);
    }

    /// <summary>Drags an item from the bag onto a toolbar slot (YOU tab).</summary>
    public IEnumerable<int> ToToolbar(string itemId, int slot)
    {
        foreach (int x in OpenMenu(MenuTab.You)) yield return x;
        int from = BagSlotOf(itemId);
        if (from < 0) throw new InvalidOperationException($"no {itemId} in the bag to put on the toolbar");
        foreach (int x in Drive.DragWidget($"bag:{from}", $"bar:{slot}")) yield return x;
    }

    /// <summary>The block a block id (any it has had) is carried and priced as: a door family's head.</summary>
    public string BlockOf(string blockId) => GalHack.Items.Bridge.BuildingBridge.ItemBlockOf(Game.Zone.Data.Catalogue.Type(blockId));

    /// <summary>The item of a block, by any id it has had.</summary>
    public string BlockItem(string blockId) => Game.Zone.Data.Items.BlockItem(BlockOf(blockId)).Id;

    /// <summary>Drags a stack of a block's item from the bag onto a toolbar slot (blocks are items, carried in stacks).</summary>
    public IEnumerable<int> BlockToToolbar(string blockId, int slot)
    {
        string item = BlockItem(blockId);
        if (Game.Mode != GalHack.Items.GameMode.Creative)
        {
            foreach (int x in ToToolbar(item, slot)) yield return x;
            yield break;
        }
        // Creative: the build palette's free shortcut.
        foreach (int x in OpenMenu(MenuTab.You)) yield return x;
        if (!Game.Menu.Root.You.ShowBlocks) foreach (int x in Drive.ClickWidget("you:blocks")) yield return x;
        foreach (int x in PageToStart("palette:up")) yield return x;
        string id = $"palette:{item}";
        for (int p = 0; p < 12 && Game.Menu.RectOf(id) == null; p++)
            foreach (int x in Drive.ClickWidget("palette:down")) yield return x;
        foreach (int x in Drive.DragWidget(id, $"bar:{slot}")) yield return x;
    }

    /// <summary>Orders items at a constructor's panel (the fabricator on YOU, or the CORE tab's): its category toggle, then paging to the item's row.</summary>
    public IEnumerable<int> Order(string key, string itemId, int count)
    {
        string id = $"order:{key}:{itemId}:{count}";
        ItemView view = ItemViews.Get($"recipes:{key}");
        ItemGroup group = ItemView.GroupOf(Game.Zone.Data.Items.Item(itemId));
        if (view.Show != group)
        {
            foreach (int x in Drive.Wait(1)) yield return x;
            foreach (int x in Drive.ClickWidget($"recipes:{key}:cat:all")) yield return x;
            foreach (int x in Drive.ClickWidget($"recipes:{key}:cat:{group.ToString().ToLowerInvariant()}")) yield return x;
        }
        foreach (int x in PageToStart($"{key}:up")) yield return x;
        foreach (int x in ClickPaged(id, $"{key}:down", 30)) yield return x;
    }

    /// <summary>Orders any number by clicking +10, +5 and +1 as a player would.</summary>
    public IEnumerable<int> OrderMany(string key, string itemId, int count)
    {
        foreach (int step in new[] { 10, 5, 1 })
            for (; count >= step; count -= step)
                foreach (int x in Order(key, itemId, step)) yield return x;
    }

    /// <summary>Why the last <see cref="MakeAll"/> stopped short of its bill (what is short and why), or null if it made it all.</summary>
    public string Short { get; private set; }

    /// <summary>
    /// Waits on a constructor's player orders as a player watches its panel: until they are done, or until it says it lacks raw
    /// material (<see cref="GalHack.Items.Production.Constructor.Missing"/>: what its standing orders still need beyond its storage
    /// that nothing here can make, so it never comes by itself while its sub-parts are made), or the time runs out.
    /// </summary>
    public IEnumerable<int> WaitOn(GalHack.Items.Production.Constructor c, float seconds) =>
        WaitFor(() => c.Orders.Count + c.SubParts.Count == 0 || !c.Missing.IsEmpty, seconds);

    /// <summary>The deposit an item is dug from, or null if it isn't dug from the ground.</summary>
    public DepositKind? DugFrom(string itemId) =>
        Enum.GetValues<DepositKind>().Cast<DepositKind?>().FirstOrDefault(k => Game.Tool.OreOf(k.Value)?.Id == itemId);

    /// <summary>
    /// Makes sure a bill's worth is on hand (in a storage and the bag together): orders what is short at a constructor's panel and
    /// waits on it (<see cref="WaitOn"/>), again if something was used up on the way, as a player re-orders what is still missing.
    /// When the constructor says it lacks raw material it digs that, goes back (<paramref name="back"/>: to the constructor, its
    /// panel open) and stores it, and its orders go on. What it can't get (not dug from the ground, no deposit in reach, the dig
    /// refused), or a wait that runs out, stops it at once, saying what is short and why in <see cref="Short"/>.
    /// </summary>
    public IEnumerable<int> MakeAll(string key, GalHack.Items.Production.Constructor c, SharedStorage at, Bill bill, float seconds, Func<IEnumerable<int>> back)
    {
        Short = null;
        var items = Game.Zone.Data.Items;
        for (int round = 0; round < 4; round++)
        {
            var shortfall = new Bill();
            foreach (var (id, n) in bill)
            {
                int have = at.Count(id) + Pack[id];
                if (have < n) shortfall.Add(id, n - have);
            }
            if (shortfall.IsEmpty) yield break;
            foreach (var (id, n) in shortfall)
                foreach (int x in OrderMany(key, id, n)) yield return x;
            for (int topUp = 0; ; topUp++)
            {
                foreach (int x in WaitOn(c, seconds)) yield return x;
                Bill missing = c.Missing;
                if (missing.IsEmpty)
                {
                    if (c.Orders.Count + c.SubParts.Count == 0) break;
                    Short = $"{c.Def.Name} still at its orders after {seconds:F0} s: {c.Status}";
                    Log(Short);
                    yield break;
                }
                if (topUp == 3 || missing.Ids.Any(id => DugFrom(id) == null))
                {
                    Short = $"{c.Def.Name} short of {string.Join("; ", c.Blockers)}{(topUp == 3 ? $", after {topUp} top-ups" : ", not dug from the ground")}";
                    Log(Short);
                    yield break;
                }
                Log($"({c.Def.Name} says it is short of {items.Describe(missing, 6)}: dug as a player tops up)");
                foreach (int x in CloseMenu()) yield return x;
                foreach (var (id, n) in missing)
                {
                    DepositKind kind = DugFrom(id).Value;
                    int had = Pack[id];
                    foreach (int x in Gather(kind, had + n, retry: true)) yield return x;
                    if (Pack[id] < had + n)
                    {
                        Short = $"{c.Def.Name} short of {n} {items.Item(id).Name}: {Pack[id] - had} dug, no more from any {kind} deposit within reach{(Game.Suit.Dead ? " (the sleeper died)" : "")}";
                        Log(Short);
                        yield break;
                    }
                }
                foreach (int x in back()) yield return x;
                foreach (int x in Drive.ClickWidget("storage:store-raw")) yield return x;
                if (missing.Ids.FirstOrDefault(id => Pack[id] > 0) is string kept)
                {
                    Short = $"{c.Def.Name} short of {items.Describe(missing, 6)}: dug, but {Pack[kept]} {items.Item(kept).Name} stayed in the bag on STORE ORE + MATS ({at.FreeSu:F0} SU free)";
                    Log(Short);
                    yield break;
                }
            }
        }
    }

    /// <summary>On the CORE tab, picks a structure or machine near by its button (nothing if it isn't near).</summary>
    public IEnumerable<int> PickCore(object v)
    {
        int i = Game.Menu.Root.Core.Near().IndexOf(v);
        if (i >= 0) foreach (int x in Drive.ClickWidget($"core:pick:{i}")) yield return x;
    }

    /// <summary>Unlocks a tech-tree node on the TECH tab by clicking it.</summary>
    public IEnumerable<int> Unlock(string nodeId)
    {
        TechNode node = Game.Progress.Node(nodeId);
        foreach (int x in OpenMenu(MenuTab.Tech)) yield return x;
        Game.Menu.Root.Tech.Reveal(nodeId); // the tree scrolls: bring the node into the window
        foreach (int x in Drive.ClickWidget($"tech:tab:{node.Tab}")) yield return x;
        foreach (int x in Drive.ClickWidget($"tech:{nodeId}")) yield return x;
    }

    // ---- Hands ---------------------------------------------------------------------------------

    public IEnumerable<int> Select(int slot)
    {
        if (Pack.Selected != slot) foreach (int x in Drive.Tap(Key.Key1 + slot)) yield return x;
        foreach (int x in Drive.Wait(1)) yield return x;
    }

    /// <summary>The Sleeper tool in hand, in a mode (Q switches).</summary>
    public IEnumerable<int> Tool(Slice.Player.ToolMode mode)
    {
        int slot = Enumerable.Range(0, PlayerInventory.ToolbarSlots).First(i => Pack.Grid[i].Item == "sleeper-tool");
        foreach (int x in Select(slot)) yield return x;
        for (int i = 0; i < 3 && Game.Tool.Mode != mode; i++) foreach (int x in Drive.Tap(Key.Q)) yield return x;
        foreach (int x in Drive.Wait(1)) yield return x;
    }

    /// <summary>The plating gun in hand (made free in the suit fabricator if there's none): onto a toolbar slot and selected.</summary>
    public IEnumerable<int> PlatingGun()
    {
        if (!Pack.Has(PlayerInventory.PlatingGun)) Pack.Add(PlayerInventory.PlatingGun, 1);
        foreach (int x in CoreScanStage.Hold(this, PlayerInventory.PlatingGun, _ => { })) yield return x;
        foreach (int x in Drive.Wait(1)) yield return x;
    }

    /// <summary>The paint gun in hand, onto a toolbar slot and selected.</summary>
    public IEnumerable<int> PaintGun()
    {
        if (!Pack.Has(PlayerInventory.PaintGun)) Pack.Add(PlayerInventory.PaintGun, 1);
        foreach (int x in CoreScanStage.Hold(this, PlayerInventory.PaintGun, _ => { })) yield return x;
        foreach (int x in Drive.Wait(1)) yield return x;
    }

    /// <summary>Fires the tool at a point: look, click, let the blast go.</summary>
    public IEnumerable<int> ShootAt(Func<Vector3> at, int shots = 1)
    {
        foreach (int x in Tool(Slice.Player.ToolMode.Gather)) yield return x;
        for (int s = 0; s < shots; s++)
        {
            foreach (int x in Drive.LookAt(at(), 4)) yield return x;
            Controls.Primary = true;
            Controls.PrimaryPressed = true;
            Drive.Face(at());
            yield return 0;
            Controls.Primary = false;
            foreach (int x in Drive.Wait(14)) yield return x;
        }
    }

    /// <summary>Fires the tool into the air: 4 m up, 8 m out on the first of eight headings with nothing in its reach (a bolt at
    /// a block, a piece or the ground in reach works it instead of firing).</summary>
    public IEnumerable<int> ShootIntoTheAir()
    {
        foreach (int x in Tool(Slice.Player.ToolMode.Gather)) yield return x;
        Vector3 ahead = Game.Survivor.WorldLook() with { Y = 0f }, at = default;
        for (int k = 0; k < 8; k++)
        {
            at = Game.Survivor.WorldEye() + ahead.Normalized().Rotated(Vector3.Up, k * Mathf.Pi / 4f) * 8f + Vector3.Up * 4f;
            foreach (int x in Drive.LookAt(at, 4)) yield return x;
            yield return 0;
            if (!Game.Tool.HasTarget && !Game.Tool.OnPlace && !Game.Tool.OnBlock) break;
        }
        foreach (int x in ShootAt(() => at)) yield return x;
    }

    // ---- Gathering ---------------------------------------------------------------------------

    readonly HashSet<(int, int)> _triedDeposits = new();

    /// <summary>
    /// The nearest deposit of a kind not dug at yet, on dry ground (its ore body's centre), or null. Of those, first one on gentle
    /// ground a straight walk reaches without going over a drop: the walker slides off a cliff's edge and can't climb back.
    /// </summary>
    public Vector3? NextDeposit(DepositKind kind, float within = 700f, bool retry = false)
    {
        var left = Deposits(kind, within).Where(at => retry ? NearestOre(at, at, kind) != null : !_triedDeposits.Contains(((int)at.X, (int)at.Z))).Take(12).ToList();
        Vector3 from = Game.Survivor.WorldFeet;
        return left.Where(at => Walkable(from, at)).Cast<Vector3?>().FirstOrDefault() ?? left.Cast<Vector3?>().FirstOrDefault();
    }

    /// <summary>Whether a straight walk from a point to another goes over no drop (<see cref="Driver.Drop"/> in a <see cref="Driver.Stride"/>, what the walker climbs) and ends on gentle ground.</summary>
    public bool Walkable(Vector3 from, Vector3 to)
    {
        SurfaceZone zone = Game.Zone;
        Vector3 flat = new(to.X - from.X, 0f, to.Z - from.Z);
        int steps = (int)MathF.Ceiling(flat.Length() / Driver.Stride);
        float was = zone.Grounds.Natural(from.X, from.Z);
        for (int i = 1; i <= steps; i++)
        {
            Vector3 p = from + flat * (i / (float)steps);
            float h = zone.Grounds.Natural(p.X, p.Z);
            if (MathF.Abs(h - was) > Driver.Drop || h < 0.5f) return false;
            was = h;
        }
        float g = zone.Grounds.Natural(to.X, to.Z);
        for (int k = 0; k < 8; k++)
            if (MathF.Abs(zone.Grounds.Natural(to.X + MathF.Cos(k * 0.785f) * 6f, to.Z + MathF.Sin(k * 0.785f) * 6f) - g) > Driver.Drop) return false;
        return true;
    }

    /// <summary>
    /// The deposits of a kind within a distance (their ore bodies' centres), nearest first, of those the Sleeper tool can dig from
    /// the ground: dry, near enough the surface (what the scanner shows), clear of places and of the bunker's way.
    /// </summary>
    public IEnumerable<Vector3> Deposits(DepositKind kind, float within)
    {
        SurfaceZone zone = Game.Zone;
        Vector3 from = Game.Survivor.WorldFeet;
        var found = new List<(float dist, Vector3 at)>();
        foreach (Deposit d in zone.Planet.Map.Deposits.InRect(from.X - within, from.Z - within, from.X + within, from.Z + within))
        {
            if (d.Kind != kind) continue;
            zone.Planet.Source.OreCentre(d, out double ox, out double oy, out double oz);
            Vector3 at = zone.Planet.NearestCopy(new Vector3((float)ox, (float)oy, (float)oz), from);
            // Dry, and near enough the surface for the Sleeper tool (it can't cut deep rock): what the scanner shows.
            if (zone.Grounds.Natural(at.X, at.Z) < 0.5f || zone.Grounds.Natural(at.X, at.Z) - at.Y > Slice.Surface.DepositFinder.MaxDepth) continue;
            // Not in or beside a place (its rooms are dug into the ground under it).
            // A big place (a crashed capital ship) reaches far from its origin cell: clear of its whole footprint too.
            if (zone.Planet.Pois.Any(poi => new Vector2(poi.Origin.X - at.X, poi.Origin.Z - at.Z).Length() < 60f || OffFootprint(poi, at) < 25f)) continue;
            // Dry: not under a lake or a river either (the sea is below 0.5 m).
            if (zone.Water.LiquidAt(at.X, at.Z, out _)) continue;
            if (Game.Bunker != null && Game.Bunker.WayOut(Game.PodOf(Game.Local)).Append(Game.Bunker.RoomCentre).Any(w => w.DistanceTo(at) < 10f)) continue; // dug through by the bunker
            float dist = new Vector2(at.X - from.X, at.Z - from.Z).Length();
            if (dist < within) found.Add((dist, at));
        }
        return found.OrderBy(f => f.dist).Select(f => f.at);
    }

    /// <summary>How far a point lies outside a place's footprint, across the ground (0 inside it).</summary>
    float OffFootprint(PlanetSurface.Poi.PoiSite poi, Vector3 at)
    {
        var box = poi.Footprint;
        Vector3 mid = Game.Zone.Planet.NearestCopy(new Vector3((box.Min.X + box.Max.X) * 0.5f, 0f, (box.Min.Z + box.Max.Z) * 0.5f), at);
        float dx = MathF.Max(0f, MathF.Abs(at.X - mid.X) - (box.Max.X - box.Min.X) * 0.5f);
        float dz = MathF.Max(0f, MathF.Abs(at.Z - mid.Z) - (box.Max.Z - box.Min.Z) * 0.5f);
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>Digs ore of a kind out of the nearest deposits until the bag holds enough.</summary>
    public IEnumerable<int> Gather(DepositKind kind, int enough, float within = 700f, bool retry = false)
    {
        ItemDef ore = Game.Tool.OreOf(kind);
        foreach (int x in Tool(Slice.Player.ToolMode.Gather)) yield return x;
        for (int deposit = 0; deposit < 8 && Pack[ore.Id] < enough; deposit++)
        {
            if (Game.Suit.Dead)
            {
                Log($"(dead while gathering {kind}: {Game.Suit.Sim.Player.DeathCause} at {Game.Survivor.WorldFeet})");
                yield break;
            }
            if (NextDeposit(kind, within, retry) is not Vector3 at)
            {
                Log($"no more {kind} deposits within {within:F0} m");
                yield break;
            }
            _triedDeposits.Add(((int)at.X, (int)at.Z));
            int got0 = Pack[ore.Id];
            foreach (int x in DigOut(at, kind, enough)) yield return x;
            Log($"({kind} deposit {deposit + 1} at {at}, ground {Game.Zone.Grounds.Natural(at.X, at.Z):F1}: +{Pack[ore.Id] - got0}, {Pack[ore.Id]}/{enough})");
        }
    }

    /// <summary>Walks to a deposit (its ore body's centre) and digs its ore with the tool in hand until the bag holds enough or it gives no more.</summary>
    public IEnumerable<int> DigOut(Vector3 at, DepositKind kind, int enough)
    {
        ItemDef ore = Game.Tool.OreOf(kind);
        // The uncommon ores lie a kilometre apart and more: as long as a walk there takes.
        float far = new Vector2(at.X - Game.Survivor.WorldFeet.X, at.Z - Game.Survivor.WorldFeet.Z).Length();
        foreach (int x in Drive.WalkTo(at, 3.5f, MathF.Max(90f, 30f + far / 3f))) yield return x;
        int idle = 0;
        bool surfaced = false;
        var store = Game.Zone.Planet.Terrain.Store;
        for (int pulse = 0; pulse < 240 && idle < 12 && Pack[ore.Id] < enough && !Game.Suit.Dead; pulse++)
        {
            Vector3 eye = Game.Survivor.WorldEye();
            Vector3? target = NearestOre(at, eye, kind);
            if (target is not Vector3 t) break;
            // Digging down through soil and rock to a buried bed is progress too.
            int before = Pack[ore.Id] + store.RemovedCount;
            // Ore overhead out of reach from under the ground (come at from a cave under it): up onto the surface over it,
            // to dig down to it from there, once; still under it after that, on to the next deposit.
            if (t.Y - eye.Y > 2f && eye.DistanceTo(t) > Game.Zone.Data.Rules.Tool.Reach - 1f && new Vector2(t.X - eye.X, t.Z - eye.Z).Length() <= 4f && Drive.Below() > 2.5f)
            {
                if (surfaced) break;
                surfaced = true;
                foreach (int x in Drive.Surface(t)) yield return x;
                Log($"(ore {t.Y - eye.Y:F0} m over the eye from under the ground: up to {Game.Survivor.WorldFeet}, {Drive.Below():F1} m under)");
                continue;
            }
            // Walk over a deposit; one buried under the feet is dug down to, a ball at a time.
            if (new Vector2(t.X - eye.X, t.Z - eye.Z).Length() > 4f && eye.DistanceTo(t) > 6.5f)
                foreach (int x in Drive.WalkTo(t, 1.2f, 5f)) yield return x;
            else
            {
                foreach (int x in Drive.HoldPrimary(t, 2)) yield return x;
                for (int i = 0; i < 10; i++) yield return 0;
            }
            idle = Pack[ore.Id] + store.RemovedCount > before ? 0 : idle + 1;
            if (idle == 3)
                Log($"(digging at {t}: eye {eye} {eye.DistanceTo(t):F1} m off; the tool's target {(Game.Tool.HasTarget ? Game.Tool.Target.ToString() : "none")}, {Game.Tool.TargetVerdict}, on a block {Game.Tool.OnBlock}, hand {Game.Pack.Hand}, mode {Game.Tool.Mode}, dead {Game.Suit.Dead} ({Game.Suit.Sim.Player.DeathCause}), menu {Game.Menu.IsOpen}, screen {Game.MachineScreens.Pointer.Target?.Name})");
        }
    }
    /// <summary>The nearest cell of a kind of ore still in the ground round a deposit's centre.</summary>
    public Vector3? NearestOre(Vector3 centre, Vector3 eye, DepositKind kind)
    {
        var store = Game.Zone.Planet.Terrain.Store;
        Vector3? best = null;
        float bestD = float.MaxValue;
        int cx = (int)MathF.Floor(centre.X), cy = (int)MathF.Floor(centre.Y), cz = (int)MathF.Floor(centre.Z);
        for (int y = -6; y <= 6; y++)
        for (int z = -6; z <= 6; z++)
        for (int x = -6; x <= 6; x++)
        {
            var cell = new TerrainDigging.Terrain.Int3(cx + x, cy + y, cz + z);
            if (store.MaterialAt(cell) != TerrainDigging.Terrain.CellMaterial.Ore || Game.Zone.Planet.Source.OreKindAt(cell) != kind) continue;
            var p = new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f);
            float d = p.DistanceTo(eye);
            if (d < bestD) { bestD = d; best = p; }
        }
        return best;
    }

    /// <summary>
    /// Whether this world has no life: an airless one (<see cref="Planets.Gen.PlanetSpec.Airless"/>, the rule its flora and
    /// creatures read) grows no plants and keeps no creatures. If so, prints that a check of <paramref name="what"/> is skipped.
    /// </summary>
    public bool Lifeless(string what)
    {
        if (!Game.Zone.Planet.Spec.Airless) return false;
        GD.Print($"SKIP  {what}: an airless world grows no plants and keeps no creatures");
        return true;
    }

    /// <summary>Walks to the nearest plant and cuts it.</summary>
    public IEnumerable<int> CutPlant()
    {
        foreach (int x in Tool(Slice.Player.ToolMode.Gather)) yield return x;
        var tried = new HashSet<long>();
        int cut = Game.Tool.PlantsCut;
        // The nearest plant you can walk up to; the next one if a bank or a cliff is in the way.
        for (int attempt = 0; attempt < 4 && Game.Tool.PlantsCut == cut; attempt++)
        {
            Vector3 feet = Game.Survivor.WorldFeet;
            var plant = Game.Zone.Streamer.FloraNear(feet, 150f)
                .Where(p => p.Root.Y > 0.6f && !tried.Contains(p.Id) && MathF.Abs(p.Root.Y - feet.Y) < 4f)
                .OrderBy(p => p.Root.DistanceTo(feet)).FirstOrDefault();
            if (plant.Id == 0) yield break;
            tried.Add(plant.Id);
            foreach (int x in Drive.WalkTo(plant.Root, 1.8f, 40f)) yield return x;
            // Gathering chips: a plant takes a pulse or two, a tree some seconds.
            for (int i = 0; i < 900 && Game.Tool.PlantsCut == cut; i++)
            {
                Drive.Face(plant.Root + Vector3.Up * 0.9f);
                Controls.Primary = true;
                yield return 0;
            }
            Controls.Primary = false;
        }
        foreach (int x in Drive.Wait(20)) yield return x;
    }

    // ---- Placing -----------------------------------------------------------------------------

    /// <summary>Puts what is on a toolbar slot down on the ground at a point (a core or a device).</summary>
    public IEnumerable<int> PlaceOnGround(int slot, Vector3 at)
    {
        // Within reach of the spot first (the build tool reaches 9 m).
        if (Game.Survivor.WorldEye().DistanceTo(at) > 7f) foreach (int x in Drive.WalkTo(at, 4.5f, 30f)) yield return x;
        foreach (int x in Select(slot)) yield return x;
        foreach (int x in Drive.LookAt(at, 8)) yield return x;
        bool seen = Game.Zone.Look(Game.Survivor, 20f, GalHack.Physics.Engine.Mask.Solid, out LookHit look);
        if (!seen || look.Point.DistanceTo(at) > 1.5f)
            Log($"(placing on the ground at {at}: the look from {Game.Survivor.WorldEye()} {(seen ? $"meets {look.Collider} on {look.Vessel?.Name} at {look.Point}, {look.Distance:F1} m" : "meets nothing")}; aboard {Game.Survivor.Aboard?.Name}, menu {Game.Menu.IsOpen})");
        string verdict = Game.Builder.Verdict;
        int inHand = Game.Pack.Grid[slot].Count;
        foreach (int x in Drive.Click()) yield return x;
        foreach (int x in Drive.Wait(3)) yield return x;
        if (Game.Pack.Grid[slot].Count == inHand)
        {
            Log($"(placing on the ground at {at} from {Game.Survivor.WorldEye()}: nothing went down; \"{verdict}\", look {look.Distance:F1} m: over it on the jetpack, as a player would)");
            foreach (int x in Drive.HopToward(at, 8f, 2.5f, () => Game.Pack.Grid[slot].Count != inHand, () => { Controls.PrimaryPressed = true; Controls.Primary = true; })) yield return x;
        }
    }

    /// <summary>
    /// The face on a structure's ground level, nearest its core, where a block goes on whole as the build tool turns it: found on the
    /// structure as it stands, so a device's size or a block built before never stands in its way.
    /// </summary>
    public (Int3 on, Dir face) RoomFor(Vessel v, string block)
    {
        GalHack.Structures.Structure s = v.Structure;
        BlockType type = Game.Zone.Data.Catalogue.Type(block);
        Block b = Building.Make(s, type, null, Game.Builder.Rot);
        foreach (var (cell, _) in s.Cells().Where(c => c.pos.Y == 0).OrderBy(c => Math.Abs(c.pos.X) + Math.Abs(c.pos.Z)).ThenBy(c => c.pos.X).ThenBy(c => c.pos.Z))
            foreach (Dir face in new[] { Dir.PosX, Dir.NegX, Dir.PosZ, Dir.NegZ })
                if (!s.Has(cell + face.Vec()) && Building.Check(s, Footprint.AnchorFor(type, b.Rot, cell + face.Vec(), face), b) == PlaceError.None) return (cell, face);
        throw new InvalidOperationException($"no face on {s.Name}'s ground level takes a {type.Id} whole");
    }

    /// <summary>
    /// Places the block on a toolbar slot against one face of a structure's block, by looking at
    /// that face and clicking, from where the sleeper stands. True if a block went down there.
    /// </summary>
    public IEnumerable<int> PlaceBlock(int slot, Vessel v, Int3 on, Dir face, Action<bool> placed = null)
    {
        foreach (int x in Select(slot)) yield return x;
        Int3 target = on + face.Vec();
        float cell = v.Structure.Grid.CellSize;
        N.Vector3 centre = StructureBridge.CellCenter(v.Structure, on) + face.Vec().ToVector3() * (cell * 0.49f);
        int before = v.Structure.Count;
        // Standing where the block would go: step back out of it, as a player would.
        if (InCell(v, target))
        {
            // Out along the face for a side, aside across the ground for one above or under the block (a leg).
            N.Vector3 feetHere = v.Body.InParentToLocal(Game.Survivor.Body.WorldPosition);
            N.Vector3 aside = new(feetHere.X - centre.X, 0f, feetHere.Z - centre.Z);
            aside = aside.LengthSquared() > 1e-4f ? N.Vector3.Normalize(aside) : N.Vector3.UnitX;
            N.Vector3 outward = face.Vec().Y == 0 ? face.Vec().ToVector3() : aside;
            Log($"(stepping out of {target} on {v.Name}: feet {feetHere} in its frame)");
            foreach (int x in Drive.WalkTo(v.ToWorld(centre + outward * (cell * 1.5f + 2f)), 0.6f, 8f)) yield return x;
            foreach (int x in WaitFor(() => Game.Survivor.Body.OnFloor, 3)) yield return x; // (down off a hop over what stood in the way)
        }
        // Where the ground stands against the face, aim at what shows of it, as a player would.
        var aims = new List<N.Vector3> { centre };
        if (face.Vec().Y == 0) aims.Add(centre + N.Vector3.UnitY * (cell * 0.4f));
        // Click only with the ghost on that face, as a player would: a walker settling on a slope
        // drifts the crosshair, and a click on anything else spends the block somewhere unwanted.
        bool OnFace() => Game.Builder.TargetVessel == v && Game.Builder.PlaceCell == target;
        for (int round = 0; round < 2 && !OnFace(); round++)
        {
            foreach (N.Vector3 aim in aims)
            {
                foreach (int x in Drive.LookAt(v.ToWorld(aim), 6)) yield return x;
                if (OnFace()) break;
            }
            if (OnFace() || face.Vec().Y != 0) break;
            // The face can't be seen from here: a step up to it, clear of the cell it wants.
            N.Vector3 close = centre + face.Vec().ToVector3() * (cell + 1f);
            foreach (int x in Drive.WalkTo(v.ToWorld(close), 0.5f, 6f)) yield return x;
        }
        // The rest of a big block can still reach where the sleeper stands: back off it a metre at a time, as a player would, while the tool says so.
        for (int back = 0; back < 5 && OnFace() && Game.Builder.Verdict.StartsWith("YOU"); back++)
        {
            N.Vector3 here = v.Body.InParentToLocal(Game.Survivor.Body.WorldPosition);
            N.Vector3 off = face.Vec().Y == 0 ? face.Vec().ToVector3() : new(here.X - centre.X, 0f, here.Z - centre.Z);
            Log($"(stepping back from {target} on {v.Name}: {Game.Builder.Verdict}, feet {here} in its frame)");
            foreach (int x in Drive.WalkTo(v.ToWorld(here + N.Vector3.Normalize(off)), 0.3f, 4f)) yield return x;
            foreach (N.Vector3 aim in aims)
            {
                foreach (int x in Drive.LookAt(v.ToWorld(aim), 6)) yield return x;
                if (OnFace()) break;
            }
        }
        if (OnFace()) foreach (int x in Drive.Click()) yield return x;
        foreach (int x in Drive.Wait(2)) yield return x;
        bool ok = v.Structure.Has(target) && v.Structure.Count > before;
        if (!ok) Log($"(placing at {target} on {v.Name}: {Game.Builder.Verdict}; feet {Game.Survivor.WorldFeet}, {v.Body.InParentToLocal(Game.Survivor.Body.WorldPosition)} in its frame, ghost {Game.Builder.PlaceCell} on {Game.Builder.TargetVessel?.Name}, aboard {Game.Survivor.Aboard?.Name}, frame {Game.Survivor.Body.Frame?.Id})");
        placed?.Invoke(ok);
    }

    /// <summary>
    /// The Sleeper tool's shot at one block of a structure, from where the sleeper stands: aimed at its face, or at what shows of it
    /// where the ground stands against it, and fired only with the tool on that very cell, as a player would. A shot at anything else
    /// takes down the wrong thing. Says whether that cell is empty after it.
    /// </summary>
    public IEnumerable<int> TakeDown(Vessel v, Int3 cell, Dir face, Action<bool> taken = null)
    {
        foreach (int x in Tool(Slice.Player.ToolMode.Gather)) yield return x;
        float size = v.Structure.Grid.CellSize;
        N.Vector3 centre = StructureBridge.CellCenter(v.Structure, cell) + face.Vec().ToVector3() * (size * 0.49f);
        bool OnCell() => Game.Builder.HasTarget && Game.Builder.TargetVessel == v && Game.Builder.TargetCell == cell;
        foreach (float up in face.Vec().Y == 0 ? new[] { 0f, 0.4f } : new[] { 0f })
        {
            foreach (int x in Drive.LookAt(v.ToWorld(centre + N.Vector3.UnitY * (size * up)), 6)) yield return x;
            if (OnCell()) break;
        }
        bool on = OnCell();
        // Held until it goes: the tool waits between its shots.
        if (on) foreach (int x in Drive.HoldPrimary(null, 120, () => !v.Structure.Has(cell))) yield return x;
        else Log($"(no shot at {cell} on {v.Name}: on {(Game.Builder.HasTarget ? $"{Game.Builder.TargetCell} of {Game.Builder.TargetVessel?.Name ?? "the ground"}" : "nothing")}; feet {v.Body.InParentToLocal(Game.Survivor.Body.WorldPosition)} in its frame)");
        foreach (int x in Drive.Wait(3)) yield return x;
        taken?.Invoke(on && !v.Structure.Has(cell));
    }

    bool InCell(Vessel v, Int3 cell)
    {
        N.Vector3 d = N.Vector3.Abs(v.Body.InParentToLocal(Game.Survivor.Body.WorldPosition) - StructureBridge.CellCenter(v.Structure, cell));
        float reach = v.Structure.Grid.CellSize * 0.5f + 0.8f;
        return d.X < reach && d.Z < reach;
    }

    /// <summary>Turns the block in hand with R and T until it faces a way (tapped like a player: the fewest taps that get there).</summary>
    public IEnumerable<int> TurnTo(int rotation)
    {
        var seen = new Dictionary<int, List<Key>> { [Game.Builder.Rot] = new() };
        var queue = new Queue<int>();
        queue.Enqueue(Game.Builder.Rot);
        while (queue.Count > 0 && !seen.ContainsKey(rotation))
        {
            int r = queue.Dequeue();
            foreach (var (key, axis) in new[] { (Key.R, 1), (Key.T, 0) })
            {
                int next = Orientations.Rotate(r, axis, 1);
                if (seen.ContainsKey(next)) continue;
                seen[next] = new List<Key>(seen[r]) { key };
                queue.Enqueue(next);
            }
        }
        foreach (Key k in seen.TryGetValue(rotation, out var keys) ? keys : new List<Key>())
            foreach (int x in Drive.Tap(k)) yield return x;
    }

    /// <summary>The block turn whose thrust pushes along a direction (a thruster's push is its -z).</summary>
    public static int ThrustingAlong(Dir push)
    {
        for (int o = 0; o < Orientations.Count; o++)
            if (Orientations.ToWorld(o, Dir.NegZ) == push && (push is Dir.PosY or Dir.NegY ? Orientations.ToWorld(o, Dir.PosY) is Dir.PosZ or Dir.NegZ : Orientations.ToWorld(o, Dir.PosY) == Dir.PosY)) return o;
        return Orientations.Identity;
    }

    /// <summary>
    /// The small vessel the real-player test and the screenshots build on a core set down on the
    /// ground: a column up from the core to a deck above head height, a generator, struts and a
    /// gyro round it, a main engine at the back, the seat and a container for its fuel on top (reached
    /// with a hop on the jetpack), and under the deck two lift jets and three legs, looked up at from
    /// beside. Each block goes on a face its mounting allows (a seat by its base, a thruster not by its
    /// nozzle, a leg by its top).
    /// </summary>
    public static readonly (string block, Int3 on, Dir face, Dir? push)[] VesselLayout = DeckLayout();

    /// <summary>The toolbar slots <see cref="VesselLayout"/>'s blocks go on (the core goes on 3).</summary>
    public static readonly Dictionary<string, int> VesselSlots = new()
    {
        ["chair"] = 4, ["generator"] = 5, ["container"] = 6, ["gyro"] = 7, ["thruster"] = 8, ["steel"] = 1, ["gear"] = 2, ["capacitor-t1"] = 0,
    };

    static (string block, Int3 on, Dir face, Dir? push)[] DeckLayout()
    {
        Int3 deck = new(0, 2, 0);
        Int3 at(int x, int z) => deck + new Int3(x, 0, z);
        return new (string, Int3, Dir, Dir?)[]
        {
            // The column, from hops: the deck's underside clears the sleeper's eyes, so legs can go under it.
            ("steel", Int3.Zero, Dir.PosY, null), ("steel", new Int3(0, 1, 0), Dir.PosY, null),
            // The deck round the column's top, from its sides.
            ("generator", deck, Dir.PosX, null), ("steel", deck, Dir.NegX, null), ("steel", deck, Dir.NegZ, null),
            ("steel", at(0, -1), Dir.NegZ, null), ("gyro", deck, Dir.PosZ, null), ("thruster", at(0, 1), Dir.PosZ, Dir.NegZ),
            ("steel", at(0, 1), Dir.NegX, null), // (at(1, 1) is the generator's other cell)
            // A retro at the nose, to brake.
            ("thruster", at(0, -2), Dir.NegZ, Dir.PosZ),
            // On top, from hops: the seat, a container (its core storage, for its fuel), and a jet pushing down, to come down under control.
            ("chair", deck, Dir.PosY, null), ("container", at(-1, 1), Dir.PosY, null), ("thruster", at(1, 0), Dir.PosY, Dir.NegY),
            // Under the deck, from beside: lift jets and three legs.
            ("thruster", at(1, 0), Dir.NegY, Dir.PosY), ("thruster", at(-1, 0), Dir.NegY, Dir.PosY),
            ("gear", at(1, 1), Dir.NegY, null), ("gear", at(0, -2), Dir.NegY, null), ("gear", at(-1, 1), Dir.NegY, null),
            // Last, its bank, off the deck's side across from the generator (after the hops onto the deck, so never under the hopper's feet):
            // a core's own charge keeps lights on but never lifts it (decisions.md, "Capacitor tiers, meagre core").
            ("capacitor-t1", at(-1, 0), Dir.NegX, null),
        };
    }

    /// <summary>Builds <see cref="VesselLayout"/> on a vessel's core, from toolbar slots by block, walking round it to see each face. Counts what went down.</summary>
    public IEnumerable<int> BuildVessel(Vessel v, IReadOnlyDictionary<string, int> slots, Action<int> placed)
    {
        int ok = 0;
        Vector3 centre = v.Body.InParentPosition.ToGodot();
        foreach (var (block, on, face, push) in VesselLayout)
        {
            N.Vector3 cell = StructureBridge.CellCenter(v.Structure, on);
            Vector3 at = v.ToWorld(cell);
            // A side face from out in front of it; a bottom face from just beside the block,
            // looking up under it; a top face from beside it, on a hop of the jetpack.
            Vector3 outward = face is Dir.NegY or Dir.PosY ? v.ToWorld(new N.Vector3(on.X, 0, on.Z) * 2f + new N.Vector3(on.X == 0 && on.Z == 0 ? -1 : 0, 0, 0)) - centre
                : v.ToWorld(face.Vec().ToVector3()) - centre;
            outward.Y = 0f;
            outward = outward.LengthSquared() < 1e-4f ? Vector3.Back : outward.Normalized();
            Int3 target = on + face.Vec();
            bool done = false;
            // Where to stand: tried nearer and further until the crosshair is on that very face,
            // as a player shuffles until the ghost sits where they want it.
            // Under the deck, further out last: a block spanning two cells (a landing pad) hangs where you'd stand.
            float[] distances = face == Dir.NegY ? new[] { 0.1f, 0.75f, 1.1f, 1.7f, 2.3f } : face == Dir.PosY ? new[] { 1.6f, 1.2f, 2.2f } : new[] { 2.4f, 1.8f, 3.2f };
            foreach (float d in distances)
            {
                if (done) break;
                Vector3 stand = at + outward * d;
                foreach (int x in WalkAround(centre, new Vector3(stand.X, 0, stand.Z), 4.5f)) yield return x;
                foreach (int x in Select(slots[block])) yield return x;
                foreach (int x in TurnTo(push is Dir along ? ThrustingAlong(along) : Orientations.Identity)) yield return x;
                if (face == Dir.PosY) foreach (int x in HopAndPlace(slots[block], v, on, face, p => done = p)) yield return x;
                else
                {
                    // Under the deck, crouched: on ground rising toward the craft the eye stands level with its underside.
                    Controls.Hold(Key.Ctrl, face == Dir.NegY);
                    N.Vector3 aim = cell + face.Vec().ToVector3() * (v.Structure.Grid.CellSize * 0.49f);
                    foreach (int x in Drive.LookAt(v.ToWorld(aim), 6)) yield return x;
                    if (Game.Builder.TargetVessel == v && Game.Builder.PlaceCell == target)
                        foreach (int x in PlaceBlock(slots[block], v, on, face, p => done = p)) yield return x;
                    Controls.Hold(Key.Ctrl, false);
                }
            }
            if (done) ok++;
            else Log($"(could not place the {block} at {target}: the crosshair was on {Game.Builder.TargetCell}, placing at {Game.Builder.PlaceCell}, \"{Game.Builder.Verdict}\")");
        }
        placed(ok);
    }

    /// <summary>A top face out of sight from the ground: up on the jetpack, looking down at it, and a click at the top of the hop.</summary>
    public IEnumerable<int> HopAndPlace(int slot, Vessel v, Int3 on, Dir face, Action<bool> placed)
    {
        float cell = v.Structure.Grid.CellSize;
        N.Vector3 local = StructureBridge.CellCenter(v.Structure, on) + face.Vec().ToVector3() * (cell * 0.49f);
        Int3 target = on + face.Vec();
        bool done = false;
        for (int attempt = 0; attempt < 3 && !done; attempt++)
        {
            int before = v.Structure.Count;
            bool clicked = false;
            // Up on the jetpack, watching the ghost: click only once it sits on that face, as a
            // player would (a click on anything else puts the block somewhere unwanted).
            Controls.Hold(Key.Space);
            for (int i = 0; i < 90 && !clicked; i++)
            {
                Drive.Face(v.ToWorld(local));
                yield return 0;
                bool high = Game.Survivor.WorldEye().Y > v.ToWorld(local).Y + 0.4f;
                if (high && Game.Builder.TargetVessel == v && Game.Builder.PlaceCell == target)
                {
                    Drive.Face(v.ToWorld(local));
                    Controls.PrimaryPressed = true;
                    Controls.Primary = true;
                    clicked = true;
                    yield return 0;
                    Controls.Primary = false;
                }
            }
            if (!clicked) Log($"(the hop's crosshair: on {Game.Builder.TargetCell} of {Game.Builder.TargetVessel?.Name}, placing at {Game.Builder.PlaceCell}, eye {Game.Survivor.WorldEye().Y - v.ToWorld(local).Y:F2} m above the face)");
            Controls.Hold(Key.Space, false);
            foreach (int x in WaitFor(() => Game.Survivor.Body.OnFloor, 5)) yield return x;
            done = v.Structure.Has(target) && v.Structure.Count > before;
        }
        if (!done) Log($"(placing at {target} on {v.Name} from a hop: {Game.Builder.Verdict})");
        placed(done);
    }
    /// <summary>Walks round something (a structure) at a radius to reach a point on its far side, the way a person walks round a building rather than into it.</summary>
    public IEnumerable<int> WalkAround(Vector3 centre, Vector3 to, float radius)
    {
        Vector3 from = Game.Survivor.WorldFeet;
        float a0 = MathF.Atan2(from.Z - centre.Z, from.X - centre.X), a1 = MathF.Atan2(to.Z - centre.Z, to.X - centre.X);
        float turn = Mathf.Wrap(a1 - a0, -MathF.PI, MathF.PI);
        int steps = (int)MathF.Ceiling(MathF.Abs(turn) / (MathF.PI / 4f));
        for (int i = 1; i <= steps; i++)
        {
            float a = a0 + turn * i / steps;
            var p = new Vector3(centre.X + MathF.Cos(a) * radius, 0f, centre.Z + MathF.Sin(a) * radius);
            foreach (int x in Drive.WalkTo(p, 1.2f, 15f)) yield return x;
        }
        foreach (int x in Drive.WalkTo(to, 0.6f, 15f)) yield return x;
    }

    /// <summary>Walks to stand a few metres from a point on the side facing away from another point.</summary>
    public IEnumerable<int> StandOff(Vector3 at, Vector3 from, float distance)
    {
        Vector3 dir = at - from;
        dir.Y = 0f;
        dir = dir.LengthSquared() < 1e-3f ? Vector3.Forward : dir.Normalized();
        Vector3 stand = at + dir * distance;
        foreach (int x in Drive.WalkTo(stand, 0.8f, 40f)) yield return x;
    }

    /// <summary>
    /// A flat, dry spot about this far from a point, clear of structures and devices, not down in a hollow and not dug into (for a base or a
    /// vessel): every spot of six rings out from there (16 to a ring, 6 m apart), flatter first, then less flat; then the next six rings
    /// out, never any less flat, round the whole world. None on it is a SET-UP MISS: never ground that wasn't checked.
    /// Dry over its whole span, or as far round as <paramref name="dry"/> asks (a craft driven off it rides on a pool beside it).
    /// </summary>
    public Vector3 FlatSpot(Vector3 near, float distance, float startAngle = 0f, float spread = 0.35f, float within = float.MaxValue, float span = 5f, float dry = 0f, Func<Vector3, bool> taken = null)
    {
        SurfaceZone zone = Game.Zone;
        var world = zone.Grounds.Of(near);
        float reach = Math.Max(world.Width, world.Height) / 2f; // (past that the rings wrap round onto ground looked at)
        float[] allows = { spread, spread * 2f, spread * 4f };
        var rings = new (Vector3 Ground, float Worst, Vector3 Raw)[96];
        int looked = 0, wet = 0, rough = 0, built = 0;
        float least = float.PositiveInfinity;
        for (int first = 0; first / 16 * 6f <= reach; first += rings.Length)
        {
            for (int k = 0; k < rings.Length; k++)
            {
                int i = first + k;
                float a = startAngle + i * 0.61f, r = distance + (i / 16) * 6f;
                Vector3 raw = zone.Grounds.NaturalAt(near.X + MathF.Cos(a) * r, near.Z + MathF.Sin(a) * r), g = Held(raw);
                rings[k] = (g, float.PositiveInfinity, raw);
                looked++;
                if (g.Y <= 1f || MathF.Abs(g.Y - near.Y) > within) { wet++; continue; } // under the water line, or not at about the height asked
                float worst = 0f, rise = 0f;
                for (int d = 0; d < 8; d++)
                {
                    float b = d * MathF.Tau / 8f;
                    for (float r2 = span; r2 >= 5f; r2 /= 2f)
                        worst = MathF.Max(worst, MathF.Abs(zone.Grounds.Natural(g.X + MathF.Cos(b) * r2, g.Z + MathF.Sin(b) * r2) - g.Y));
                    // Not the floor of a hollow (a crater's): ground rising round it past its span would bury what is built at its edge.
                    rise = MathF.Max(rise, zone.Grounds.Natural(g.X + MathF.Cos(b) * span * 1.6f, g.Z + MathF.Sin(b) * span * 1.6f) - g.Y);
                }
                worst = MathF.Max(worst, rise - 1f);
                least = MathF.Min(least, worst);
                if (worst >= allows[^1]) rough++;
                else if (!Dry(g, MathF.Max(span, dry))) wet++;
                else if (!Clear(g, span) || taken?.Invoke(g) == true) built++;
                else rings[k].Worst = worst;
            }
            foreach (float allow in allows)
                foreach (var (g, worst, raw) in rings)
                    if (worst < allow) return Found(g, raw);
        }
        throw new InvalidOperationException($"SET-UP MISS: no flat, dry, clear spot {span:F0} m round anywhere on this world ({distance + reach:F0} m round {near})"
            + $" (of {looked} looked at: {wet} under water or off the height asked, {rough} rising {allows[^1]:F2} m or more across it (the flattest {least:F2} m), {built} built on, dug, in a ruin or under something)");
    }

    /// <summary>Dry all over: every point of a lattice (12 m, closer on a small round) across the round is over the water line and out of the world's water or lava.</summary>
    bool Dry(Vector3 g, float span)
    {
        SurfaceZone zone = Game.Zone;
        float step = MathF.Min(12f, span / 2f);
        for (float x = -span; x <= span; x += step)
            for (float z = -span; z <= span; z += step)
                if (x * x + z * z <= span * span && (zone.Grounds.Natural(g.X + x, g.Z + z) <= 1f || zone.Water != null && zone.Water.LiquidAt(g.X + x, g.Z + z, out _)))
                    return false;
        return true;
    }

    /// <summary>
    /// Dry land about this far from a point, however the ground lies, with nothing else within <paramref name="span"/> of it: no
    /// place, ruin or road's works, no structure or device, not the bunker's mound (for a structure that meets the ground by its own
    /// rule, a base founded or a vessel landed). The first of rings out from there (16 to a ring, 6 m apart), round the whole world;
    /// none is a SET-UP MISS.
    /// </summary>
    public Vector3 OpenSpot(Vector3 near, float distance, float span, float startAngle = 0f)
    {
        SurfaceZone zone = Game.Zone;
        var world = zone.Grounds.Of(near);
        float reach = Math.Max(world.Width, world.Height) / 2f;
        int looked = 0, wet = 0, taken = 0;
        bool Open(Vector3 g) =>
            zone.Planet.Pois.All(s => zone.Places.DistanceTo(s, g) > span) && !PlacesIn(g, span) && (Game.Bunker == null || !Game.Bunker.OnMound(g, span))
            && zone.Vessels.All(v => v.Body.InParentPosition.ToGodot().DistanceTo(g) > span + 30f) && zone.Devices.All(d => d.GlobalPosition.DistanceTo(g) > span + 8f);
        for (int i = 0; i / 16 * 6f <= reach; i++)
        {
            float a = startAngle + i * 0.61f, r = distance + (i / 16) * 6f;
            Vector3 raw = zone.Grounds.NaturalAt(near.X + MathF.Cos(a) * r, near.Z + MathF.Sin(a) * r), g = Held(raw);
            looked++;
            if (!Dry(g, span)) wet++;
            else if (!Open(g)) taken++;
            else return Found(g, raw);
        }
        throw new InvalidOperationException($"SET-UP MISS: no dry, open spot {span:F0} m round anywhere on this world ({distance + reach:F0} m round {near})"
            + $" (of {looked} looked at: {wet} with water in it, {taken} by a place, ruin, road, structure, device or the bunker)");
    }

    /// <summary>
    /// A ground point in the copy of the world the game keeps things in: a point a ring took across a seam from where it started
    /// (a whole planet off, on a wrapping world) goes round as the game takes anything set down there (<see cref="SurfaceZone.WrapOf"/>),
    /// so what a scene sets down from a spot, and what it measures there, is where the game holds it. In orbit, as it is.
    /// </summary>
    public Vector3 Held(Vector3 g) => Game.Zone.Planet == null ? g : g + Game.Zone.WrapOf(g);

    /// <summary>A spot found, said where it lay across a seam (where it was looked for a whole planet off the game's copy, <see cref="Held"/>).</summary>
    static Vector3 Found(Vector3 g, Vector3 raw)
    {
        if (g.DistanceTo(raw) > 1f)
            GD.Print($"  (set-up: the spot looked for at {raw.X:F0}, {raw.Z:F0} lies across a seam: taken at {g.X:F0}, {g.Z:F0}, in the copy of the world the game keeps things in)");
        return g;
    }

    /// <summary>
    /// Whether the sky over a pad is open, as a builder looks up before setting down something that has to fly off it: nothing a hull
    /// meets (a crown, a ledge, a structure) over its middle or its edge, for as high as the tallest tree stands.
    /// </summary>
    public bool OpenSky(Vector3 ground, float span)
    {
        for (int k = 0; k < 9; k++)
        {
            float b = k * MathF.Tau / 8f, r = k == 8 ? 0f : span;
            var from = new N.Vector3(ground.X + MathF.Cos(b) * r, ground.Y + 1f, ground.Z + MathF.Sin(b) * r);
            if (Game.Zone.Host.World.Query.Ray(from, from + N.Vector3.UnitY * 120f, GalHack.Physics.Layers.VesselMask, null, out _)) return false;
        }
        return true;
    }

    /// <summary>Where a walk from a point starts: down in the bunker, at the top of its way out (the walk climbs out first, <see cref="Driver.WalkTo"/>).</summary>
    public Vector3 WalksFrom(Vector3 p) => Game.Bunker is { } b && b.Below(p, Game.Zone) ? b.Outside : p;

    /// <summary>A spot clear of structures and devices, off the bunker's mound, out of ruins, not dug into, open to the sky, and with no tree or boulder in the way of building there.</summary>
    bool Clear(Vector3 g, float span) => Room(g, span) && OpenSky(g, span) && !Grown(g);

    /// <summary>
    /// Whether anything grows or lies where a builder walks round what they set down there (5 m each way, up to a tall tree's crown). Read from the
    /// terrain's own scatter: a tree is solid only near somebody, so no ray finds it on a pad picked from 40 m off (<see cref="OpenSky"/>). A wider
    /// craft's own pad is cleared by <see cref="ClearPad"/>.
    /// </summary>
    bool Grown(Vector3 g) => Game.Zone.Scatter.In(new Transform3D(Basis.Identity, g), new Vector3(-5f, -1f, -5f), new Vector3(5f, 30f, 5f)).Count > 0;

    /// <summary>The same, whatever grows over it.</summary>
    public bool Room(Vector3 g, float span) =>
        Game.Zone.Vessels.All(v => v.IsWreck || v == Game.Bunker?.Ruin || v.Body.InParentPosition.ToGodot().DistanceTo(g) > 14f) && Game.Zone.Devices.All(d => d.GlobalPosition.DistanceTo(g) > 8f)
        && (Game.Bunker == null || !Game.Bunker.OnMound(g, 8f)) && !RuinAt(g, span) && !Hollowed(g, span);

    /// <summary>Whether the ground within a span of a point has been dug or opens on a cave (a hole the height map doesn't show): the cell just under its natural surface is air.</summary>
    public bool Hollowed(Vector3 ground, float span)
    {
        var store = Game.Zone.Planet.Terrain.Store;
        for (int k = 0; k < 9; k++)
            foreach (float r in k == 8 ? new[] { 0f } : new[] { span * 0.5f, span })
            {
                float b = k * MathF.Tau / 8f, x = ground.X + MathF.Cos(b) * r, z = ground.Z + MathF.Sin(b) * r;
                var cell = new TerrainDigging.Terrain.Int3((int)MathF.Floor(x), (int)MathF.Floor(Game.Zone.Grounds.Natural(x, z)) - 1, (int)MathF.Floor(z));
                if (store.MaterialAt(cell) == TerrainDigging.Terrain.CellMaterial.Air) return true;
            }
        return false;
    }

    /// <summary>
    /// Creative's PLACE for a whole blueprint, from the edge of level ground big enough for it and facing across it (PLACE
    /// searches ahead of the sleeper): up to five flat spots out from where the sleeper stands, each farther, rougher and
    /// turned on from the last. Reports the vessel, its shapes made, or null and the last refusal.
    /// </summary>
    public IEnumerable<int> PlaceWhole(GalHack.Structures.Structure plan, Action<Vessel, string> placed, float spread = 0.5f)
    {
        var (lo, hi) = plan.Bounds();
        float radius = 0.5f * new Vector2(hi.X - lo.X + 1, hi.Z - lo.Z + 1).Length();
        Vessel v = null;
        string why = null;
        for (int attempt = 0; attempt < 5 && v == null; attempt++)
        {
            Vector3 spot = FlatSpot(Game.Survivor.WorldFeet, 60f + 40f * attempt, attempt * 1.3f, spread + attempt * 0.5f, span: MathF.Max(14f, radius));
            Vector3 stand = spot - Vector3.Forward * (radius + 4f);
            Game.Survivor.PlaceOutside((Game.Zone.Grounds.NaturalAt(stand.X, stand.Z) + Vector3.Up * 0.2f).ToNumerics());
            foreach (int x in Drive.UntilSettled(20)) yield return x;
            Game.Survivor.Yaw = 0f;
            Game.Survivor.Pitch = 0f;
            foreach (int x in Drive.Wait(30)) yield return x;
            Slice.Construction.WholePlacement job = Game.Builder.PlaceWhole(plan);
            for (int t = 0; t < 600 && !job.Done; t++) yield return 0;
            v = job.Vessel;
            why = job.Why ?? (job.Done ? why : "still placing after 10 s");
            for (int t = 0; t < 300 && v != null && (v.PendingShapes > 0 || v.View.Waiting > 0); t++) yield return 0;
        }
        placed(v, why);
    }

    /// <summary>Takes a test's vessel out of the world, as one whose last block is gone goes: nothing it leaves falls on what comes next.</summary>
    /// <summary>
    /// A clearing: every tree and boulder with a trunk, a limb or a crown within this reach of a point is felled for good, those that aren't solid yet too:
    /// read from the terrain's own scatter as <see cref="ClearPad"/> does, waited for here. (Read from what was solid, ground nobody had been near was
    /// called clear, and its trees came up later among what was tested there.) Vessels collide with trunks and crowns, so a craft tested among them is
    /// held by them. Returns how many went.
    /// </summary>
    public static int Clearing(SurfaceZone zone, Vector3 at, float reach) =>
        Cleared(zone, at, reach, zone.Scatter.Later(at.ToNumerics(), reach + Overhang).GetAwaiter().GetResult());

    /// <summary>Those of the scatter's solids still standing with any part over the round about a point go, each plant once. Returns how many went.</summary>
    static int Cleared(SurfaceZone zone, Vector3 middle, float reach, List<PlanetSurface.Terrain.FloraSolid> near)
    {
        var gone = new Dictionary<long, N.Vector3>();
        foreach (var s in near.OrderByDescending(f => f.IsTrunk)) // (its trunk first: a tree is felled where it is rooted)
        {
            Vector3 at = zone.Planet.NearestCopy(s.Center, middle), lean = s.IsTrunk ? s.Basis.Y * s.Extents.Y : Vector3.Zero;
            float off = new Vector2(at.X - middle.X, at.Z - middle.Z).Length(), wide = ScatterSolids.Reach(s) + new Vector2(lean.X, lean.Z).Length();
            if (off < reach + wide && !zone.Planet.Felled.Contains(s.Id)) gone.TryAdd(s.Id, at.ToNumerics());
        }
        zone.Uproot(gone.Select(g => (g.Key, g.Value)));
        return gone.Count;
    }

    /// <summary>How much farther than a craft's own reach its pad is cleared, m: it sways as it goes up, is set down a little off, and is built on.</summary>
    const float RoomToFly = 6f;

    /// <summary>How far past that the scatter is looked at, m: a crown or a leaning limb reaches out over its foot.</summary>
    const float Overhang = 16f;

    /// <summary>
    /// SETUP SHORTCUT (printed): a pad a craft is to fly off, cleared before it stands there: every tree and boulder with a trunk, a limb
    /// or a crown over the round the craft reaches, whichever way it is turned, is felled for good. Read from the terrain's own scatter,
    /// as a landing ship reads its spot (<see cref="SkyTraffic"/>), so ground no sleeper is near is cleared the same: its trees are solid
    /// only once somebody comes, so no ray finds them there (<see cref="OpenSky"/>), and they came up inside the craft and held it down
    /// (T7.24). Trees not known in a minute are a SET-UP MISS.
    /// </summary>
    public static IEnumerable<int> ClearPad(SurfaceZone zone, Vector3 pad, GalHack.Structures.Structure craft)
    {
        var (lo, hi) = craft.Bounds();
        return ClearRound(zone, pad, new Vector2(Math.Max(-lo.X, hi.X) + 1, Math.Max(-lo.Z, hi.Z) + 1).Length() * craft.Grid.CellSize + RoomToFly);
    }

    /// <summary>SETUP SHORTCUT (printed): the round about a point cleared the same way, as far as <paramref name="reach"/> (m).</summary>
    static IEnumerable<int> ClearRound(SurfaceZone zone, Vector3 pad, float reach)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        List<PlanetSurface.Terrain.FloraSolid> near;
        while ((near = zone.Scatter.Near(pad.ToNumerics(), reach + Overhang)) == null)
        {
            if (clock.Elapsed.TotalSeconds > 60) throw new InvalidOperationException($"SET-UP MISS: the trees round {pad} on {zone.Name} not known in a minute, so no pad to fly off");
            yield return 0;
        }
        GD.Print($"  (setup: the pad at {pad} cleared to fly off: {Cleared(zone, pad, reach, near)} trees and boulders within {reach:F0} m or over it felled)");
    }

    /// <summary>
    /// A ruin, a road's works or a building within a span of this point, from half a metre over its ground to two spans up: they stand on
    /// the flat ground, and the ground's height doesn't show them. A place not built yet stands wherever its footprint is.
    /// </summary>
    public bool RuinAt(Vector3 ground, float span)
    {
        if (Standing(ground + Vector3.Up * (span + 0.5f), span, span * 2f) is Node body)
        {
            if (!_ruinSaid) GD.Print($"  (no pad near {ground}: {body.GetPath()} stands there)");
            _ruinSaid = true;
            return true;
        }
        // Where the ground isn't solid yet, nobody being near, nor is what the roads and the ground lay on it: the world's plan says where it will stand.
        if (!Game.Zone.Streamer.CollidesAt(ground) && WorksPlanned(Game.Zone, ground, span))
        {
            if (!_ruinSaid) GD.Print($"  (no pad near {ground}: the world's plan has a ruin, a wreck site or a road's works there)");
            _ruinSaid = true;
            return true;
        }
        PoiPlaces places = Game.Zone.Places;
        return Game.Zone.Planet.Pois.Any(s => places.PlaceOf(s) is not { Ready: true } && places.DistanceTo(s, ground) <= span);
    }

    /// <summary>
    /// Whether the world's plan has a ruin, a wreck site, a pole or any of a road's works within a reach of a point, built yet or not: its middle that
    /// near, and as much again as its own half may be (the room a hull setting down in the game's sky traffic leaves it: SkyTraffic).
    /// </summary>
    public static bool WorksPlanned(Slice.Surface.SurfaceZone zone, Vector3 ground, float reach)
    {
        const float Works = 14f;
        Vector3 c = zone.Planet.Canonical(ground);
        return zone.Infra?.PieceNear(c.X, c.Z, reach + Works) == true;
    }

    /// <summary>A body of a place, a ruin or a road's works (whatever it is named: its own node holds it) in an upright round about this middle, or null.</summary>
    Node Standing(Vector3 middle, float radius, float height)
    {
        static bool Built(Node n) => n != null && (n is Place or PlanetSurface.Poi.PoiLayer or PlanetSurface.Infra.InfraLayer || Built(n.GetParent()));
        var query = new PhysicsShapeQueryParameters3D
        {
            Shape = new CylinderShape3D { Radius = radius, Height = height },
            Transform = new Transform3D(Basis.Identity, middle),
            CollisionMask = PlanetSurface.Poi.PoiLayer.PlaceLayer,
        };
        return Game.Zone.GetWorld3D().DirectSpaceState.IntersectShape(query, 256).Select(h => h["collider"].AsGodotObject() as Node).FirstOrDefault(Built);
    }

    bool _ruinSaid;

    /// <summary>Whether anything a place, ruin or road's works stands (their collision) within a round of this point, 80 m above and below it.</summary>
    bool PlacesIn(Vector3 ground, float span) => Standing(ground, span, 160f) != null;
}
