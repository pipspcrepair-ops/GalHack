using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// A lamp's light stops at a wall, a floor and a shut door, and passes an open door, a pane and a hole (T7.34a): in <see cref="LampRooms"/>' rooms, by which
/// cells each lamp's light is let through to; then on a ship with many lamps, every cell in every lamp's reach by a line worked out apart from the
/// game's own, and no lamp taken for another. What it looks like is the "lampwalls" view's (Staging.LampWalls.cs).
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/LampWallsTest.tscn
/// </summary>
public partial class LampWallsTest : FocusScene
{
    protected override double WatchdogMinutes => 8;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        Game.Game game = Play.Game;
        Quiet(game);
        Harness.Spare(game, "the subject is the lamps, not the body");
        Vector3 spot = Play.FlatSpot(game.Start, 70f, span: 24f);
        Vessel v = LampRooms.Build(game, spot, 0.4f);
        Structure s = v.Structure;
        var feet = game.Doors.Feet;
        game.Doors.Feet = () => Array.Empty<Vector3>(); // STAGING: nobody by the door till one is
        IEnumerable<int> Settled()
        {
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            foreach (int x in Play.Drive.Wait(40)) yield return x;
            for (int i = 0; i < 600 && !v.View.Relit; i++) yield return 0;
            foreach (int x in Play.Drive.Wait(20)) yield return x;
        }
        // Of a room's cells of air, how many a lamp's light is let through to.
        int Lights(Int3 lamp, int room) => LampRooms.Air(room).Count(c => !s.TryGetBlock(c, out _, out Block b) || !s.TypeOf(b).IsArmor ? v.View.Sight.Sees(lamp, c) : false);
        string All(Int3 lamp) => string.Join(", ", new[] { "its room", "past the door", "past the pane", "over it" }.Select((n, i) => $"{n} {Lights(lamp, i)}"));
        const int Room = 5 * 5 * 3;
        foreach (int x in Settled()) yield return x;

        Check(v.View.LitLamps().Count() == 2 && Lights(LampRooms.Lit, 0) == Room && Lights(LampRooms.Above, 3) == Room, $"a lamp lights all of its own room ({All(LampRooms.Lit)} of {Room} cells; the one upstairs {Lights(LampRooms.Above, 3)}; {v.View.LitLamps().Count()} lit)");
        Check(Lights(LampRooms.Lit, 1) == 0 && Lights(LampRooms.Lit, 3) == 0 && Lights(LampRooms.Above, 0) == 0 && Lights(LampRooms.Above, 1) == 0 && Lights(LampRooms.Above, 2) == 0,
            $"and none of a room past a wall, a floor or a shut door (from the lit room: {All(LampRooms.Lit)}; from upstairs: {All(LampRooms.Above)})");
        int paned = Lights(LampRooms.Lit, 2);
        Check(paned is > 10 and < Room, $"a pane lets it through ({paned} of {Room} cells past it)");

        game.Doors.Feet = () => new[] { v.ToWorld(new N.Vector3(2.5f, 0.6f, 6.8f)) };
        foreach (int x in Settled()) yield return x;
        int open = Lights(LampRooms.Lit, 1);
        game.Doors.Feet = () => new[] { v.ToWorld(new N.Vector3(2.5f, 0.6f, 11f)) }; // (stepped away: a door with nobody near its structure at all stays as it is)
        foreach (int x in Settled()) yield return x;
        int shut = Lights(LampRooms.Lit, 1);
        Check(open is > 10 and < Room && shut == 0, $"a door lets it through while it stands open and not once it's shut again (open {open} of {Room} cells, shut {shut})");

        v.Hits.Shot(LampRooms.Floor, new N.Vector3(2f, 4.5f, 2f), N.Vector3.UnitY, 1e5f, DamageType.Kinetic);
        foreach (int x in Settled()) yield return x;
        int through = Lights(LampRooms.Above, 0);
        Check(!s.Has(LampRooms.Floor) && through is > 3 and < Room, $"a hole shot in a floor lets it through ({through} of {Room} cells under it; the block gone {!s.Has(LampRooms.Floor)})");

        // One in place needs no working out when it comes on, by its own switch or with every other.
        bool Out() => v.View.LitLamps().All(l => l.Cell != LampRooms.Lit);
        bool off = true;
        var late = new List<ulong>();
        foreach (bool every in new[] { false, true })
        {
            void Set(bool on) { if (every) v.LightsOn = on; else LampRooms.Switch(v, LampRooms.Lit, on); }
            Set(false);
            foreach (int x in Settled()) yield return x;
            off &= Out();
            // (Seen frame by frame: between two of the test's own steps a fast machine draws several.)
            ulong at = Engine.GetProcessFrames(), lit = 0;
            void Look() { if (lit == 0 && !Out()) lit = Engine.GetProcessFrames(); }
            GetTree().ProcessFrame += Look;
            Set(true);
            for (int i = 0; i < 200 && lit == 0; i++) yield return 0;
            GetTree().ProcessFrame -= Look;
            late.Add(lit == 0 ? ulong.MaxValue : lit - at);
            foreach (int x in Settled()) yield return x;
            off &= Lights(LampRooms.Lit, 0) == Room && Lights(LampRooms.Lit, 1) == 0;
        }
        Check(off && late.All(f => f <= 2), $"a lamp switched off lights its own room again within two frames of its switch, or the whole structure's ({string.Join(" and ", late)} frames; {All(LampRooms.Lit)})");

        // One set down anew waits for its place in the cells rather than lighting through a wall till then, then is lit.
        s.TryGet(LampRooms.Lit, out Block lamp);
        s.Clear(LampRooms.Lit);
        v.ApplyEdits();
        foreach (int x in Settled()) yield return x;
        off = Out();
        s.Set(LampRooms.Lit, lamp);
        v.ApplyEdits();
        bool early = false;
        for (int i = 0; i < 200 && !v.View.LitLamps().Any(l => l.Cell == LampRooms.Lit); i++) yield return 0;
        early = v.View.LitLamps().Any(l => l.Cell == LampRooms.Lit && v.View.Sight.NumberOf(l.Cell) == null);
        foreach (int x in Settled()) yield return x;
        Check(off && !early && v.View.LitLamps().Any(l => l.Cell == LampRooms.Lit) && Lights(LampRooms.Lit, 0) == Room, $"a lamp set down anew lights its room once it is worked out, never through a wall first ({All(LampRooms.Lit)})");
        game.Zone.Remove(v);

        foreach (string name in new[] { "frigate", "hauler", "outpost" })
        {
            string file = Arg("plan") ?? $"res://data/blueprints/{name}.gbp";
            Structure ship = GalHack.Structures.Blueprint.Load(FileAccess.GetFileAsString(file), game.Zone.Data.Catalogue, out List<string> errors);
            if (ship == null) { Fail($"set-up: {file} doesn't load: {string.Join("; ", errors)}"); yield break; }
            foreach (int x in ManyLamps(ship, Arg("plan") ?? name)) yield return x;
            yield return 0;
            if (Arg("plan") != null) break;
        }
        game.Doors.Feet = feet;
        foreach (int x in Play.Drive.Wait(5)) yield return x;
    }

    /// <summary>A whole craft's lamps at once: what each is seen from, held against lines walked a hundredth of a cell at a time.</summary>
    IEnumerable<int> ManyLamps(Structure s, string name)
    {
        var view = new StructureMesh();
        AddChild(view);
        // It appears and nobody touches it. (Frame by frame and by the clock: a fast machine plays ticks faster than real time.)
        int want = s.Devices().Count(d => s.TypeOf(d.block).IsLight && !d.block.Off), frames = 0, early = 0;
        double lit = -1;
        var since = System.Diagnostics.Stopwatch.StartNew();
        void Look()
        {
            var on = view.LitLamps().ToList();
            early = Math.Max(early, on.Count(l => view.Sight?.NumberOf(l.Cell) == null));
            if (lit < 0) { frames++; if (on.Count == want) lit = since.Elapsed.TotalSeconds; }
        }
        view.Setup(s, deferred: true);
        double set = since.Elapsed.TotalMilliseconds;
        Look();
        GetTree().ProcessFrame += Look;
        while (lit < 0 && since.Elapsed.TotalSeconds < 5) yield return 0;
        GetTree().ProcessFrame -= Look;
        Check(want > 0 && lit is >= 0 and <= 1, $"an untouched {name}'s {want} lamps are all lit within a second of its appearing ({(lit < 0 ? $"{view.LitLamps().Count()} lit after five" : $"{lit * 1000:F0} ms, {frames} frames")}; set up in {set:F1} ms)");
        Check(early == 0, $"and no lamp of the {name} is lit before it is known where it is seen from ({early} at once)");
        LampSight sight = view.Sight;
        if (sight == null) { view.QueueFree(); yield break; } // (never worked out: said above)
        var lamps = view.LitLamps().ToList();
        if (lamps.Count == 0) { Fail($"set-up: the {name} has no lamp lit"); view.QueueFree(); yield break; }
        var cells = new CellMap(s);
        var stops = new HashSet<Int3>(cells.Cells().Where(c => (c.Is & CellMap.StopsLight) != 0).Select(c => c.Cell));
        bool Stops(N.Vector3 p) => stops.Contains(new Int3((int)MathF.Round(p.X), (int)MathF.Round(p.Y), (int)MathF.Round(p.Z)));
        float cell = s.Grid.CellSize;
        var (low, high) = s.Bounds();
        int asked = 0, leaks = 0, dark = 0;
        string first = "";
        foreach (var (at, light, number) in lamps)
        {
            var from = new N.Vector3(light.Position.X, light.Position.Y, light.Position.Z) / cell;
            var own = new Int3((int)MathF.Round(from.X), (int)MathF.Round(from.Y), (int)MathF.Round(from.Z));
            for (int k = 0; k < 400; k++)
            {
                float r = light.OmniRange / cell;
                var c = own + new Int3(Rolled.Next(-(int)r, (int)r + 1), Rolled.Next(-(int)r, (int)r + 1), Rolled.Next(-(int)r, (int)r + 1));
                if (stops.Contains(c) || c.X < low.X || c.Y < low.Y || c.Z < low.Z || c.X > high.X || c.Y > high.Y || c.Z > high.Z) continue;
                var mid = new N.Vector3(c.X, c.Y, c.Z);
                if (N.Vector3.Distance(mid, from) > r) continue;
                bool Free(N.Vector3 to)
                {
                    int steps = (int)(N.Vector3.Distance(from, to) * 100f) + 1; // (a hundredth of a cell: a line that clips a corner is stopped by it)
                    for (int i = 0; i <= steps; i++) if (N.Vector3.Lerp(from, to, i / (float)steps) is var p && Stops(p) && new Int3((int)MathF.Round(p.X), (int)MathF.Round(p.Y), (int)MathF.Round(p.Z)) != own) return false;
                    return true;
                }
                asked++;
                bool sees = sight.Sees(at, c);
                // (With a little room to every side: a line along the very edge two blocks meet at reaches nothing.)
                if (!sees && Free(mid) && Enumerable.Range(0, 8).All(i => Free(mid + new N.Vector3((i & 1) - 0.5f, (i >> 1 & 1) - 0.5f, (i >> 2) - 0.5f) * 0.05f))) { dark++; if (first == "") first = $"the lamp at {at} not let through to {c}"; }
                // In sight of no part of the cell, walls and all: nothing of it may be lit.
                if (sees && !Free(mid) && !Enumerable.Range(0, 27).Any(i => Free(mid + new N.Vector3(i % 3 - 1, i / 3 % 3 - 1, i / 9 - 1) * 0.49f))) { leaks++; if (first == "") first = $"the lamp at {at} let through to {c}"; }
            }
        }
        Check(sight.Unnumbered == 0 && asked > 40 && leaks == 0 && dark == 0, $"on the {name} each of {lamps.Count} lamps lights what a line from it reaches, and nothing else ({asked} cells asked, {leaks} lit through a wall, {dark} left dark, {sight.Unnumbered} with no number{(first == "" ? "" : $": {first}")})");
        var shines = lamps.Select(l => l.Light.LightSpecular).ToList();
        Check(lamps.All(l => Mathf.RoundToInt((l.Light.LightSpecular - 0.5f) * 4194304f) == view.LampOwn * 32 + l.Number) && shines.All(q => q is >= 0.5f and < 0.52f),
            $"and each lamp of the {name} carries its number in its shine, too little to see ({shines.Min():F4} to {shines.Max():F4} of 0.5)");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        List<LampAt> all = lamps.Select(l => new LampAt(l.Cell, new N.Vector3(l.Light.Position.X, l.Light.Position.Y, l.Light.Position.Z), l.Light.OmniRange)).ToList();
        for (int i = 0; i < 3; i++) new StructureSky().Flood(cells, all);
        double with = watch.Elapsed.TotalMilliseconds / 3;
        watch.Restart();
        for (int i = 0; i < 3; i++) new StructureSky().Flood(cells);
        GD.Print($"  (the {name}'s light worked out on its worker: {with:F1} ms with its {lamps.Count} lamps, {watch.Elapsed.TotalMilliseconds / 3:F1} without; numbers up to {lamps.Max(l => l.Number)})");
        view.QueueFree();
    }
}
