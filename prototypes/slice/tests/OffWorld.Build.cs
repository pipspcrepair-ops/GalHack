using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using Godot;
using Slice.Game;
using Slice.Items;
using Slice.Surface;
using Slice.Vehicles;
using Slice.Vessels;
using Wildlife;
using static GalHack.Testing.Checks;
using S = GalHack.Structures;

namespace Slice.Tests;

/// <summary>
/// Off the start world building, claiming, chairs, doors and their fields, bikes and the game's hooks work as on it, through the world
/// the sleeper is in (root-fix T2.5 slice 2). MoonTest checks them in orbit and on a moon, FoldTest's building at another star.
/// </summary>
public static partial class OffWorld
{
    /// <summary>
    /// The build tool in the world the sleeper is in: a block placed on a row of their own, a device set down and a blueprint set down
    /// where they look (on the ground, or in open space at the tool's reach). The row stands 5.5 m off, past its core screen's reach.
    /// </summary>
    public static IEnumerable<int> Builds(Game.Game g, Driver drive, string where)
    {
        SurfaceZone here = g.Local.Body.Zone;
        g.Progress.AllOpen = true;
        foreach (var (item, n) in g.Builder.TotalCost(g.StarterPlan)) g.Pack.Add(item, n);
        GD.Print($"  (setup {where}: the tech tree opened, the Skiff's parts handed over)");
        float bearing = Bearing(g, 5.5f);
        Vessel ours = TestRows.Row(g, Claim.Sleepers, true, bearing, out S.Int3[] cells, 5.5f, MathF.PI / 2f);
        foreach (int x in drive.Wait(20)) yield return x;
        S.Int3 aim = cells.FirstOrDefault(c => here.Look(g.Survivor.WorldEye(), (TestRows.FaceOf(g, ours, c) - g.Survivor.WorldEye()).Normalized(), 12f, Mask.Solid, out LookHit l) && l.Vessel == ours && l.Cell == c, cells[3]);
        foreach (int x in InHand(g, drive, "iron-plated")) yield return x;
        int blocks = ours.Structure.Count, placed = g.Builder.Placed;
        foreach (int x in drive.LookAt(TestRows.FaceOf(g, ours, aim), 8)) yield return x;
        string said = g.Builder.Verdict;
        foreach (int x in drive.Click()) yield return x;
        foreach (int x in drive.Wait(10)) yield return x;
        Check(ours.Structure.Count > blocks && g.Builder.Placed > placed && g.Builder.Zone == here,
            $"{where}: a block placed on a row of the sleeper's own: {ours.Structure.Count - blocks} more blocks ({said}; the build tool on {g.Builder.Zone.Name}, the row {ours.Body.Position.ToGodot().DistanceTo(g.Survivor.WorldEye()):F1} m off)");
        here.Remove(ours);

        // A device and a blueprint set down where the row stood, clear now (behind the sleeper may be their own craft).
        Vector3 toward = new(MathF.Cos(bearing), 0f, MathF.Sin(bearing));
        Vector3 Open(float off) => here.HasGround ? here.Grounds.NaturalAt(g.Survivor.WorldFeet.X + toward.X * off, g.Survivor.WorldFeet.Z + toward.Z * off)
            : g.Survivor.WorldEye() + (toward + Vector3.Up * 0.4f).Normalized() * 30f; // (past the tool's reach: the look meets nothing, so open space)
        foreach (int x in InHand(g, drive, "survival-climate-pod")) yield return x;
        int devices = here.Devices.Count;
        foreach (int x in drive.LookAt(Open(3.5f), 8)) yield return x;
        said = g.Builder.Verdict;
        foreach (int x in drive.Click()) yield return x;
        foreach (int x in drive.Wait(10)) yield return x;
        Check(here.Devices.Count > devices && here.IsAncestorOf(here.Devices[^1]),
            $"{where}: a climate pod set down in this world: {here.Devices.Count - devices} more devices ({said})");
        if (here.Devices.Count > devices) g.Builder.TakeDown(here.Devices[^1]); // (out of the way of what is set down next)

        g.Builder.Project();
        // Where the row stood, or nearer if a boulder or a dip there keeps the look off open ground.
        foreach (float off in new[] { 5.5f, 4.5f, 3.5f })
            for (int i = 0; i < 100 && !g.Builder.PlanShown; i++) foreach (int x in drive.LookAt(Open(off), 1)) yield return x;
        said = g.Builder.Verdict;
        foreach (int x in drive.Click()) yield return x;
        foreach (int x in drive.Wait(10)) yield return x;
        Vessel set = g.Builder.Underway;
        Check(set != null && set.Zone == here && here.Vessels.Contains(set),
            $"{where}: a blueprint projected and set down in this world: {(set == null ? "nothing" : $"{set.Name} on {set.Zone.Name}")} ({said})");
        g.Builder.StopProjecting();
        if (set != null) here.Remove(set);
    }

    /// <summary>
    /// A core in hand set into a wreck in this world claims it through the build tool: the sleepers' now, its core's gravity on. Then
    /// a command chair on a raiders' core beside them refuses them.
    /// </summary>
    public static IEnumerable<int> Claims(Game.Game g, Driver drive, string where)
    {
        SurfaceZone here = g.Local.Body.Zone;
        float bearing = Bearing(g, 2.5f);
        Vessel wreck = TestRows.Row(g, Claim.None, false, bearing, out S.Int3[] cells, 2.5f, MathF.PI / 2f);
        foreach (int x in drive.Wait(20)) yield return x;
        S.Int3 aim = cells.OrderBy(c => TestRows.FaceOf(g, wreck, c).DistanceTo(g.Survivor.WorldEye())).First();
        foreach (int x in InHand(g, drive, "core")) yield return x;
        Vessel claimed = null;
        void Claimed(Vessel v) => claimed = v;
        g.Builder.Claimed += Claimed;
        foreach (int x in drive.LookAt(TestRows.FaceOf(g, wreck, aim), 8)) yield return x;
        string said = g.Builder.Verdict;
        foreach (int x in drive.Click()) yield return x;
        foreach (int x in drive.Wait(10)) yield return x;
        g.Builder.Claimed -= Claimed;
        Check(claimed == wreck && wreck.IsPlayers && wreck.Structure.Core != null && wreck.Structure.GravityOn && wreck.Body.Core != null && wreck.Zone == here,
            $"{where}: a core set into a wreck claims it: {(claimed == wreck ? "claimed" : "not claimed")}, the sleepers' {wreck.IsPlayers}, its core's gravity switched on {wreck.Structure.GravityOn} (working {wreck.Body.Core?.On}: it has no power), a {wreck.Structure.Mode} ({said}; {TestRows.FaceOf(g, wreck, aim).DistanceTo(g.Survivor.WorldEye()):F1} m off)");
        here.Remove(wreck);

        // A raiders' row with a command chair on its core, the sleeper set beside it: F refuses them.
        Vessel theirs = TestRows.Row(g, Claim.Of(Faction.Reavers), true, bearing, out _, 4f, MathF.PI / 2f);
        S.Structure s = theirs.Structure;
        var seat = new S.Int3(0, 1, 0);
        s.Set(seat, S.Building.Make(s, here.Data.Catalogue.Type("command-chair")));
        theirs.ApplyEdits();
        Vector3 was = g.Survivor.WorldFeet;
        g.Survivor.PlaceOutside((TestRows.Centre(theirs, new S.Int3(2, 0, 0)) + Vector3.Up * (s.Grid.CellSize * 0.5f + 0.05f)).ToNumerics()); // on the row, two cells along from the chair
        foreach (int x in drive.Wait(20)) yield return x;
        var lines = new List<string>();
        void Heard(string line, Color _) => lines.Add(line);
        g.Said += Heard;
        float chair = theirs.NearestChair(g.Survivor.WorldEye(), out _);
        foreach (int x in drive.Tap(Key.F)) yield return x;
        foreach (int x in drive.Wait(20)) yield return x;
        g.Said -= Heard;
        Check(g.Survivor.Seated == null && lines.Contains("NOT YOUR CORE"),
            $"{where}: a command chair on a raiders' core refuses the sleeper: seated in {g.Survivor.Seated?.Name ?? "nothing"} ({chair:F1} m from its seat; said {string.Join(", ", lines)})");
        if (g.Survivor.Seated != null) foreach (int x in drive.Tap(Key.F)) yield return x;
        here.Remove(theirs);
        g.Survivor.PlaceOutside(was.ToNumerics());
        foreach (int x in drive.Wait(10)) yield return x;
    }

    /// <summary>
    /// A room of the sleeper's own with a door and a generator set down in this world, the sleeper outside 3 m from its door: E opens
    /// it, its leaves slide back and are done, and the door's force field holds across it, drawn from the room's own power.
    /// </summary>
    public static IEnumerable<int> Doors(Game.Game g, Driver drive, string where)
    {
        SurfaceZone here = g.Local.Body.Zone;
        Vector3 ahead = Flat(g.Survivor.WorldLook()), feet = g.Survivor.WorldFeet + ahead * 14f;
        FieldRig rig = FieldRig.Build(g, here.HasGround ? new Playthrough(g).FlatSpot(g.Survivor.WorldFeet, 16f, span: 12f) : feet);
        Vessel v = rig.Room;
        S.Int3 door = FieldRig.Door;
        // STAGING: whoever its world's doors open for held 3 m off it, between its open and shut ranges, so neither the sleeper stood
        // nearer (in E's reach) opens it before the E nor a body drifting off it on a moon (known row 275) shuts it behind the E.
        var feet0 = here.Doors.Feet;
        here.Doors.Feet = () => new[] { rig.World(door.X + 3f, door.Y + 0.5f, door.Z) + Vector3.Down * 0.9f };
        Vector3 stand = rig.World(door.X + 2f, 0.5f, door.Z);
        if (here.HasGround) stand = here.Grounds.NaturalAt(stand.X, stand.Z) + Vector3.Up * 0.1f;
        Vector3 middle = rig.World(door.X, door.Y + 0.5f, door.Z);
        // Set there again if they didn't come to rest within E's reach of it (on a moon the feet may yet hang over the ground: known row 275).
        for (int i = 0; i < 3 && (i == 0 || g.Survivor.WorldEye().DistanceTo(middle) > Slice.Game.Game.UseReach - 0.2f); i++)
        {
            g.Survivor.PlaceOutside(stand.ToNumerics());
            foreach (int x in drive.Wait(40)) yield return x;
        }
        foreach (int x in drive.LookAt(middle, 8)) yield return x;
        string prompt = g.UsePrompt();
        bool Leaves() => v.Node.GetChildren().Any(n => n.Name.ToString().StartsWith("Door leaves"));
        foreach (int x in drive.Tap(Key.E)) yield return x;
        bool sliding = Leaves();
        foreach (int x in drive.Wait(45)) yield return x;
        Check(sliding && !Leaves() && BlockDoors.IsOpen(v, door) && here.Doors.Opening(v, door),
            $"{where}: E opens a door: its leaves slid back and were done (sliding {sliding}, still {Leaves()}), open {BlockDoors.IsOpen(v, door)} ({prompt}; {g.Survivor.WorldFeet.DistanceTo(middle):F1} m off)");
        double draw = here.Fields.Draw(v);
        double doorDraw = here.Data.Rules.ForceFields.DoorDraw;
        bool held = v.Rooms.FieldDoors.Contains(door) && here.Fields.DoorsShown == 1;
        v.PowerOn = false;
        foreach (int x in drive.Wait(4)) yield return x;
        double off = here.Fields.Draw(v);
        bool dropped = v.Rooms.FieldDoors.Count == 0;
        v.PowerOn = true;
        Check(held && Math.Abs(draw - doorDraw) < 1e-9 && off == 0 && dropped,
            $"{where}: the open door's force field holds on the room's own power: across it {held}, {draw:0.####} MW drawn ({doorDraw} the door's); its power off, {off:0.####} MW and the field gone {dropped}");
        here.Doors.Feet = feet0;
        here.Remove(v);
    }

    /// <summary>A hover bike set down on this world's ground and ridden: it stands in this world's bikes and rides over this world's ground.</summary>
    public static IEnumerable<int> Bike(Game.Game g, Driver drive, string where)
    {
        SurfaceZone here = g.Local.Body.Zone;
        Vector3 ahead = Flat(g.Survivor.WorldLook()), at = g.Survivor.WorldFeet + ahead * 2.5f;
        foreach (int x in InHand(g, drive, "hover-bike")) yield return x;
        int bikes = here.Bikes.All.Count;
        foreach (int x in drive.LookAt(here.Grounds.NaturalAt(at.X, at.Z), 8)) yield return x;
        foreach (int x in drive.Click()) yield return x;
        foreach (int x in drive.Wait(20)) yield return x;
        HoverBike bike = here.Bikes.All.Count > bikes ? here.Bikes.All[^1] : null;
        Vector3 by = bike == null ? g.Survivor.WorldFeet : bike.Position - bike.Right * 1.3f; // beside it, where getting off sets them (it may have gone down a little off the look)
        g.Survivor.PlaceOutside((here.Grounds.NaturalAt(by.X, by.Z) + Vector3.Up * 0.1f).ToNumerics());
        foreach (int x in drive.Wait(10)) yield return x;
        foreach (int x in drive.Tap(Key.F)) yield return x;
        foreach (int x in drive.Wait(20)) yield return x;
        Vector3 from = bike?.Position ?? default;
        // Ridden two seconds: the nearest it comes to this world's ground under it (in low gravity it may leave it over a rise).
        float over = float.PositiveInfinity;
        g.Controls.Hold(Key.W);
        for (int i = 0; i < 120; i++)
        {
            if (bike != null) over = MathF.Min(over, bike.Position.Y - here.Grounds.Top(bike.Position.X, bike.Position.Z));
            yield return 0;
        }
        g.Controls.ReleaseAll();
        foreach (int x in drive.Wait(40)) yield return x;
        float moved = bike == null ? 0f : new Vector2(bike.Position.X - from.X, bike.Position.Z - from.Z).Length();
        Check(bike != null && g.Survivor.OnBike == bike && here.IsAncestorOf(bike.Node) && moved > 1f && over is > 0.2f and < 3f,
            $"{where}: a hover bike set down here and ridden rides this world's ground: {(bike == null ? "none set down" : $"ridden {g.Survivor.OnBike == bike}, {moved:F1} m, at the least {over:F2} m over the ground here (clearance {bike.Clearance():F2} at the end)")}");
        if (g.Survivor.OnBike != null) foreach (int x in drive.Tap(Key.F)) yield return x;
        foreach (int x in drive.Wait(20)) yield return x;
        if (bike != null) here.Bikes.Remove(bike);
    }

    /// <summary>
    /// The game's hooks reach the sleeper on this world: a trader held at gunpoint tosses a bag down here, a raider's fists wound up at
    /// them show on the visor, and a Husk's hold has them. Stood out of the start world's own people (a moon may have none of its own).
    /// </summary>
    public static IEnumerable<int> Reaches(Game.Game g, Driver drive, Random rng, string where)
    {
        SurfaceZone here = g.Local.Body.Zone;
        WildlifePatch patch = here.Wildlife;
        WildSim sim = patch.Sim;
        WorldLife life = g.Surface.Wildlife.Life;
        double max = g.Suit.Sim.Data.Vitals.Health.Max;
        Vector3 ahead = Flat(g.Survivor.WorldLook());
        Vector3 Ground(float off)
        {
            Vector3 at = g.Survivor.WorldFeet + ahead * off;
            return here.Grounds.NaturalAt(at.X, at.Z);
        }

        // Open ground off from the sleeper: ahead, or the nearest bearing round from it that is clear and walkable (what this test set
        // down stands about: hulls, rows, a bike).
        Vector3 Open(float off)
        {
            Vector3 p = default;
            for (int k = 0; k < 16; k++)
            {
                float turn = (k + 1) / 2 * (k % 2 == 0 ? 1f : -1f) * MathF.Tau / 16f; // 0, then each way round in turn
                Vector3 at = g.Survivor.WorldFeet + ahead.Rotated(Vector3.Up, turn) * off;
                p = here.Grounds.NaturalAt(at.X, at.Z);
                if (!sim.Nav.Blocked(patch.PatchLocal(p)) && !sim.Steep(patch.PatchLocal(p))) break;
            }
            return p;
        }
        // Out on foot on this world's ground (the ride before can leave them standing on a hull set down here: aboard one, no one reads
        // a gun or reaches them).
        if (!g.Local.Target.OnFoot)
        {
            string on = g.Survivor.Aboard?.Name ?? "a body";
            g.Survivor.PlaceOutside((Open(4f) + Vector3.Up * 0.1f).ToNumerics());
            foreach (int x in drive.Wait(20)) yield return x;
            GD.Print($"  (staged: the sleeper stepped off {on} onto open ground, on foot {g.Local.Target.OnFoot})");
        }
        // A gunpoint offer, first (before any fight here to frighten them): a trader, welcoming, 9 m off on open ground and facing the
        // sleeper, held at the end of a pistol (set at arm's length of a drawn gun, anyone runs, and offers nothing).
        Vector3 there = patch.PatchLocal(Open(9f));
        // One with goods on them, rolled again till one has (a trader may carry nothing, and then rightly tosses nothing down).
        int Goods(Creature c) => g.BodyDrops(here, c.Species, Wildlife.Rng.For(c.Species.Seed, "drop", c.Id)).Total;
        Creature t = null;
        Herd band = null;
        for (int roll = 0; roll < 12 && (t == null || Goods(t) == 0); roll++)
        {
            if (t != null) { sim.Remove(t); sim.Herds.Remove(band); }
            Species trader = life.People.Person((ulong)rng.NextInt64(), PersonRole.Trader, Occupancy.Friendly);
            band = new Herd { Home = there, Goal = there, Center = there, Spread = 3f, Party = Party.Roll(trader, (ulong)rng.NextInt64()) };
            band.Party.Temper.Stance = Stance.Welcoming;
            sim.Herds.Add(band);
            t = sim.Spawn(trader, there, band);
        }
        Vector3 toYou = patch.PatchLocal(g.Survivor.WorldFeet) - t.Position;
        float from = WildSim.Flat(toYou).Length();
        t.Yaw = MathF.Atan2(-toYou.X, -toYou.Z);
        WeaponTest.Arm(g, "tack-pistol");
        int offered = g.Offered, offers = sim.Offers;
        Lootable bag = null;
        for (int i = 0; i < 60 * 12 && bag == null; i++)
        {
            g.Suit.Vitals.Health = max;
            (t.Noticed, band.Party.Outsider, band.Party.OutsiderSeen) = (g.Local.Target, g.Local.Target, sim.Time); // STAGING: they have seen the sleeper (on an airless moon, unheard)
            drive.Face(patch.FromPatch(t.Position) + Vector3.Up * t.Species.Figure.Height * 0.6f);
            if (g.Offered > offered) bag = here.Loot.All.LastOrDefault(l => l.Owner == t);
            yield return 0;
        }
        g.Controls.Look = Vector2.Zero;
        Check(bag != null, $"{where}: held at gunpoint, a trader tosses a bag down here ({g.Offered - offered} bags tossed, {sim.Offers - offers} offers, {Goods(t)} goods on it; it {t.State}, {WildSim.Flat(t.Position - g.Local.Target.Position).Length():F1} m off, set {from:F1} m off; drawn {g.Local.Target.Drawn})");
        sim.Kill(t, null);
        sim.Herds.Remove(band);
        foreach (int x in drive.Wait(10)) yield return x;

        // A creature's telegraph: a raider with no gun beside the sleeper winds up its fists at them (STAGING: its attack begun at once,
        // once it is drawn, rather than waiting on its mood; the wind-up and its event are the sim's own).
        Species raider = life.People.Person((ulong)rng.NextInt64(), PersonRole.Raider, Occupancy.Raider);
        raider.Figure.Prop = "";
        Creature c = sim.Spawn(raider, patch.PatchLocal(Ground(1.8f)));
        int told = 0;
        void Told(AttackEvent e) => told++;
        patch.Telegraphed += Told;
        bool shown = false, begun = false;
        for (int i = 0; i < 60 * 5 && !shown; i++)
        {
            g.Suit.Vitals.Health = max;
            begun |= i > 20 && !begun && Attacks.Start(sim, c, g.Local.Target);
            shown = g.Visor.ThreatShowing;
            yield return 0;
        }
        patch.Telegraphed -= Told;
        Check(shown, $"{where}: a raider's wind-up at the sleeper shows on their visor ({told} telegraphs here, begun {begun}; it {c.State}, drawn {c.Shown}, {WildSim.Flat(c.Position - g.Local.Target.Position).Length():F1} m off)");
        sim.Kill(c, null);
        g.Suit.Vitals.Health = max;
        foreach (int x in drive.Wait(10)) yield return x;

        // A Husk's hold.
        List<Species> hosts = life.Moving.FirstOrDefault(s => s.Husk)?.Hosts
            ?? Enumerable.Range(0, 6).Select(i => life.People.Person((ulong)rng.NextInt64(), (PersonRole)(i % 7), Occupancy.Friendly, 0.2f, husk: true)).ToList();
        Species husk = hosts.OrderBy(h => h.Figure.Height + Seizing.ReachAbove >= Seizing.StandingHead ? 0 : 1).First();
        Creature h = sim.Spawn(husk, patch.PatchLocal(Ground(1.4f)));
        h.Yaw = MathF.Atan2(ahead.X, ahead.Z);
        h.Rig.Reset(sim, h);
        foreach (int x in drive.Wait(10)) yield return x;
        Seizing.Begin(sim, h, g.Local.Target);
        foreach (int x in drive.Wait(5)) yield return x;
        Check(g.Local.HeldBy == h && g.Local.HeldIn == sim, $"{where}: a Husk's hold has the sleeper (held by {(g.Local.HeldBy == null ? "nothing" : g.Local.HeldBy == h ? "it" : "another")})");
        Seizing.Finish(sim, h);
        sim.Kill(h, null);
        g.Suit.Vitals.Health = max;
        foreach (int x in drive.Wait(10)) yield return x;
    }

    /// <summary>The bearing a row goes on: the way the sleeper looks, on the ground where it lies most level round it.</summary>
    static float Bearing(Game.Game g, float off)
    {
        Vector3 look = g.Survivor.WorldLook();
        float bearing = MathF.Atan2(look.Z, look.X);
        return g.Local.Body.Zone.HasGround ? TestRows.Levelest(g, bearing, off) : bearing;
    }

    static Vector3 Flat(Vector3 v)
    {
        v = v with { Y = 0f };
        return v.LengthSquared() < 1e-4f ? Vector3.Forward : v.Normalized();
    }

    /// <summary>An item in hand from the toolbar, one handed over if the pack has none.</summary>
    static IEnumerable<int> InHand(Game.Game g, Driver drive, string item)
    {
        PlayerInventory pack = g.Pack;
        if (!pack.Has(item)) pack.Add(item, 1);
        int slot = Enumerable.Range(0, PlayerInventory.ToolbarSlots).FirstOrDefault(i => pack.Grid[i].Item == item);
        if (pack.Grid[slot].Item != item) { pack.Grid[slot].Item = item; pack.Grid[slot].Count = 1; pack.Grid.Reconcile(); }
        pack.Selected = slot;
        foreach (int x in drive.Wait(4)) yield return x;
    }
}
