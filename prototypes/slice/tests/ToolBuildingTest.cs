using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Arms;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = PoiGenerator.Gen.Int3;

namespace Slice.Tests;

/// <summary>
/// A ship's drill and mining lasers on a generated building (T7.55): each held on a block of a settlement's outside wall wears it slowly, as
/// the Sleeper tool does (owner, 23 Dec: "the same rule across the board"); a laser puts what comes away in its ship's hold and a drill keeps nothing; the
/// people of a town at peace take the first of it as an attack; and a wrecked vehicle is taken apart the same. On a fresh random world,
/// a settlement of a random family wanted near the start and made peaceful (printed), each tool on a rig set down in the air by its wall.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/ToolBuildingTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class ToolBuildingTest : FocusScene
{
    protected override double WatchdogMinutes => 12;

    /// <summary>How far off a wall a rig's tool works from, m: inside the drill's reach.</summary>
    const float Off = 2f;

    protected override IEnumerable<int> Scenario()
    {
        var seat = new PlaceSeat();
        string family = Pick(new[] { "survivor_hamlet", "survivor_town", "frontier_base" });
        foreach (int x in PlaceSeat.Up(this, seat, World, family, mood: Mood.Peaceful)) yield return x;
        Game.Game game = seat.Game;
        Harness.Spare(game, "the subject is the walls, not the body");
        game.Zone.Wildlife.Frozen = true;
        foreach (int x in seat.AtWanted(family)) yield return x;
        if (seat.Place is not { } place) { Fail($"set-up: no {family} stands"); yield break; }
        place.Memory.Mood = Mood.Peaceful;
        foreach (int x in Hand(seat, place, family)) yield return x;
        if (Arg("part") == "hand") { game.QueueFree(); yield return 0; yield break; }
        place.Memory.Mood = Mood.Peaceful;
        var used = new HashSet<Int3>();
        foreach (string tool in new[] { "mining-laser-t2", "drill-t1", "mining-laser-t3" })
        {
            bool drill = tool == "drill-t1";
            float pace = drill ? 9f : tool == "mining-laser-t2" ? 31.25f : 78f;
            float reach = tool switch { "drill-t1" => 4f, "mining-laser-t2" => 10f, _ => 25f }; // (slice.json's "working")
            if (!Outside(game, place, used, drill ? 0f : reach - Off - 1f, out Int3 cell, out Int3 way)) { Fail($"set-up: no wall of the {family} with open air before it"); yield break; }
            used.Add(cell);
            Block was = place.Inst.Blocks.Get(cell);
            float hp = BlockInfo.HitPoints(was);
            Vessel v = Before(game, tool, place.WorldOf(cell) + V(way) * 0.5f, V(way), out string key);
            foreach (int x in seat.Drive.Wait(5)) yield return x;
            void Hold() { v.Power.ChargeMJ = v.Power.CapacityMJ; v.Bar.Fire(game.Local, game.Arms, 1f / 60f, true, false); }
            if (!used.Skip(1).Any())
            {
                for (int t = 0; t < 240 && place.Memory.Mood != Mood.Hostile; t++) { Hold(); yield return 0; }
                Check(place.Memory.Mood == Mood.Hostile, $"a {tool} on a wall of a {family} at peace is taken as an attack (now {place.Memory.Mood}, {place.Memory.Town?.People.Count ?? 0} people)");
            }
            for (int t = 0; t < 120; t++) { place.Memory.BlockDamage.Remove(cell); Hold(); yield return 0; } // (up to its full turn, the block kept whole till it's timed)
            // Four seconds' work, or the whole of it.
            float Done() => place.Inst.Blocks.Get(cell).IsAir ? hp : place.Memory.BlockDamage.GetValueOrDefault(cell);
            bool Gone() => place.Inst.Blocks.Get(cell).IsAir;
            float before = Done();
            int ticks = 0;
            if (Gone()) GD.Print($"  (the {tool} was through before it was timed)");
            var other = new Dictionary<string, int>(); // (whoever walks into its beam takes it instead of the wall: that time isn't counted)
            while (ticks < 240 && !Gone() && other.Values.Sum() < 600)
            {
                if (InTheWay(game, v, tool, way, reach) is string who) other[who] = other.GetValueOrDefault(who) + 1;
                else ticks++;
                Hold();
                yield return 0;
            }
            if (other.Count > 0) GD.Print($"  (its beam met something else: {string.Join(", ", other.Select(kv => $"{kv.Key} for {kv.Value} ticks"))})");
            float took = Done() - before, due = pace * ticks / 60f;
            Check(ticks > 0 && (Gone() ? took <= due + pace * 0.4f : MathF.Abs(took - due) <= due * 0.12f + 0.05f),
                $"a {tool} wears a {was.Material.ToString().ToLowerInvariant()} wall of the {family} at about {pace:F0} hit points a second ({took:F1} of {hp:F0} in {ticks / 60f:F2} s)");
            // The rest of a dozen blocks' worth, all but the last pulse of each: what they give is whole items only once a few have gone.
            GD.Print("  (set-up: this block and those behind it worked off, all but their last pulse)");
            Bill had = v.Storage.Contents.Clone();
            int apart = 0;
            var owed = new Dictionary<string, double>();
            var part = new Dictionary<string, double>(place.Memory.SalvageCarry); // (the part of an item it owes the ship already)
            for (int t = 0; t < 900 && apart < 12; t++)
            {
                Dictionary<string, double> worth = null;
                if (Met(game, v, tool, way, reach) is Int3 next && place.Inst.Blocks.Get(next) is { IsAir: false } b && game.Zone.Places.Yield(b) is { } pays)
                    (place.Memory.BlockDamage[next], worth) = (BlockInfo.HitPoints(b) - 0.5f, pays);
                int salvaged = game.Zone.Places.Salvaged;
                Hold();
                yield return 0;
                if (game.Zone.Places.Salvaged == salvaged) continue;
                apart += game.Zone.Places.Salvaged - salvaged;
                foreach (var (id, n) in worth ?? new()) owed[id] = owed.GetValueOrDefault(id) + n * game.Zone.Places.Rules.Salvage.ReturnRate; // (what taking a place apart gives back)
            }
            Bill got = v.Storage.Contents.Minus(had);
            string gave = game.Zone.Data.Items.Describe(got);
            // (Its generator burns some of its own fuel: only what is new to the hold counts.)
            int put = got.Where(kv => kv.Key != "biofuel").Sum(kv => kv.Value);
            if (drill) Check(apart > 0 && put == 0, $"{apart} blocks a {tool} took apart left nothing in its ship's hold ('{gave}')");
            else
            {
                if (owed.Count == 0) throw new InvalidOperationException($"SET-UP MISS: {apart} blocks behind this wall that are worth anything");
                // Whole items in the hold, and the part of one carried over to the next block.
                double Paid(string id) => got[id] + place.Memory.SalvageCarry.GetValueOrDefault(id) - part.GetValueOrDefault(id);
                Check(owed.All(o => Math.Abs(Paid(o.Key) - o.Value) <= 0.01) && got.All(kv => kv.Key == "biofuel" || owed.ContainsKey(kv.Key)), $"{apart} blocks a {tool} took apart left their materials in its ship's hold ('{gave}'; {string.Join(", ", owed.Select(o => $"{Paid(o.Key):F2} of {o.Value:F2} {o.Key}"))}, part-items with them)");
            }
            game.Zone.Remove(v);
            foreach (int x in seat.Drive.Wait(5)) yield return x;
        }
        foreach (int x in Wreck(seat)) yield return x;
        foreach (int x in Hulls(seat)) yield return x;
        game.QueueFree();
        yield return 0;
    }

    /// <summary>
    /// The Sleeper tool in a town at peace: one pulse on a wall, on a door and on a piece of dressing is taken as an attack, and that same pulse
    /// wears what it met. Each is tried from a spot of open floor with a clear look at it, the town made peaceful again before each.
    /// </summary>
    IEnumerable<int> Hand(PlaceSeat seat, Place place, string family)
    {
        Game.Game game = seat.Game;
        foreach (int x in ToolInHand(new Playthrough(game))) yield return x;
        PlaceMemory m = place.Memory;
        foreach (string what in new[] { "a wall", "a door", "a piece of dressing" })
        {
            bool Is(PoiPlaces.Hit h) => ReferenceEquals(h.Place, place) && (what == "a door" ? h.Door is { Lift: < 0 } : what == "a wall"
                ? h.Door == null && h.Piece == null && place.SecretAt(h.Cell) == null && game.Zone.Places.Yield(place.Inst.Blocks.Get(h.Cell)) != null
                : h.Piece is { Piece.Blast: null });
            IEnumerable<Vector3> marks = what == "a door" ? place.Doors.Where(d => d.Lift < 0).Select(d => place.WorldOrigin + d.Centre)
                : what == "a wall" ? place.Inst.Blocks.Cells().Where(c => place.Inst.Blocks.Get(c).Type == BlockType.Cube).Select(c => place.WorldOf(c))
                : place.Pieces().Select(d => d.Node.GlobalPosition + Vector3.Up * 0.4f);
            PoiPlaces.Hit? Met()
            {
                Vector3 eye = game.Survivor.WorldEye();
                return game.Zone.Look(game.Survivor, game.Zone.Data.Rules.Tool.Reach, Mask.Work, out LookHit hit) && hit.Collider is { } solid
                    && game.Zone.Places.Resolve(solid, hit.Point, hit.Normal, out PoiPlaces.Hit h, hit.Shape) ? h : null;
            }
            float Worn(PoiPlaces.Hit h) => h.Piece != null ? m.DecoDamage.GetValueOrDefault((h.Piece.Room.Module, h.Piece.Index)) : h.Door != null
                ? m.DoorDamage.GetValueOrDefault(h.Door.Index) : m.BlockDamage.GetValueOrDefault(h.Cell);
            PoiPlaces.Hit? before = null;
            Vector3 at = default;
            int tried = 0;
            foreach (Vector3 mark in marks.OrderBy(_ => Rolled.Next()).Take(400))
            {
                if (before != null || tried >= 40) break;
                foreach (int k in Enumerable.Range(0, 8))
                {
                    // Open floor 2 m off, headroom over it, and nothing of the town's in between.
                    Vector3 off = Vector3.Forward.Rotated(Vector3.Up, k * MathF.Tau / 8f) * 2f, over = mark + off;
                    if (!game.Zone.Look(over, Vector3.Down, 2.5f, Mask.Solid, out LookHit floor) || floor.Normal.Y < 0.9f) continue;
                    if (game.Zone.Look(floor.Point + Vector3.Up * 0.2f, Vector3.Up, 2f, Mask.Solid, out _)) continue;
                    if (game.Zone.Look(over, -off.Normalized(), 1.2f, Mask.Solid, out _)) continue;
                    tried++;
                    game.Survivor.PlaceOutside((floor.Point + Vector3.Up * 0.05f).ToNumerics());
                    foreach (int x in seat.Drive.LookAt(mark, 20)) yield return x;
                    if (Met() is not { } seen || !Is(seen)) continue;
                    (before, at) = (seen, mark);
                    break;
                }
            }
            if (before is not { } target) throw new InvalidOperationException($"SET-UP MISS: {what} of the {family} with open floor before it ({tried} spots tried)");
            m.Mood = Mood.Peaceful;
            foreach (int x in seat.Drive.LookAt(at, 30)) yield return x; // (the tool's last pulse well over)
            bool calm = m.Mood == Mood.Peaceful;
            if (Met() is not { } now || !Is(now)) throw new InvalidOperationException($"SET-UP MISS: {what} still before the tool");
            target = now;
            float was = Worn(target);
            string said = null;
            void Hear(string message, Color _) => said ??= message;
            game.Tool.Said += Hear;
            float done = 0f;
            int ticks = 0;
            for (; ticks < 10 && done <= 0f && m.Mood == Mood.Peaceful; ticks++)
            {
                seat.Drive.Face(at);
                seat.Drive.Controls.Primary = true;
                yield return 0;
                done = Worn(target) - was;
            }
            seat.Drive.Controls.Primary = false;
            done = Worn(target) - was;
            game.Tool.Said -= Hear;
            yield return 0;
            string name = target.Piece?.Piece.Name ?? what;
            Check(calm && m.Mood == Mood.Hostile, $"the Sleeper tool on {what} of a town at peace is taken as an attack ({name} of a {family}: {(calm ? "at peace" : "not at peace")} before, now {m.Mood}, '{said}', {ticks} ticks)");
            Check(done > 0f, $"and that same pulse wears {what} ({done:F2} hit points off {name})");
        }
    }

    /// <summary>A wrecked vehicle before a T2 laser: a share at a time into the ship's hold, till it is stripped.</summary>
    IEnumerable<int> Wreck(PlaceSeat seat)
    {
        Game.Game game = seat.Game;
        float pace = 31.25f, each = pace * 1.5f;
        Vector3 spot = game.Survivor.WorldFeet + Vector3.Up * 30f;
        GD.Print($"  (set-up: a registered wreck's hull in the air before a rig, three shares of {each:F0} hit points)");
        var hull = new StaticBody3D { Name = "Hull", CollisionLayer = Layers.World, CollisionMask = 0 };
        hull.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(3f, 3f, 3f) } });
        game.Zone.AddChild(hull);
        hull.GlobalPosition = spot;
        bool emptied = false;
        var wreck = new SalvageSite { Name = "Hauler", Body = hull, Left = new Bill().Add("iron-bar", 12).Add("copper-wire", 6), Shares = 3, HitPoints = each, Emptied = _ => emptied = true };
        game.Zone.Places.AddSalvage(wreck);
        Vessel v = Before(game, "mining-laser-t2", spot + Vector3.Back * 1.5f, Vector3.Back, out string key);
        foreach (int x in seat.Drive.Wait(5)) yield return x;
        int ticks = 0;
        for (; ticks < 720 && !emptied; ticks++)
        {
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            v.Bar.Fire(game.Local, game.Arms, 1f / 60f, true, false);
            yield return 0;
        }
        Check(emptied && ticks > 4 * 60 && v.Storage.Contents["iron-bar"] == 12 && v.Storage.Contents["copper-wire"] == 6,
            $"a wrecked vehicle before a ship's laser gives up its bill to the ship's hold, a share at a time ({ticks / 60f:F1} s for {3 * each:F0} hit points: {game.Zone.Data.Items.Describe(v.Storage.Contents)})");
        game.Zone.Places.RemoveSalvage(wreck);
        hull.QueueFree();
        game.Zone.Remove(v);
        foreach (int x in seat.Drive.Wait(5)) yield return x;
    }

    /// <summary>A few blocks of a wreck on no core, and of a stranger's craft, before a T2 laser and a drill: the laser's ship gets all their components, the drill's nothing.</summary>
    IEnumerable<int> Hulls(PlaceSeat seat)
    {
        Game.Game game = seat.Game;
        Vector3 spot = game.Survivor.WorldFeet + Vector3.Up * 34f;
        foreach (var (tool, whose, name) in new[] { ("mining-laser-t2", Claim.None, "a wreck"), ("mining-laser-t2", Claim.Of(Faction.Reavers), "a stranger's craft"), ("drill-t1", Claim.None, "a wreck") })
        {
            Vessel v = Before(game, tool, spot, Vector3.Back, out string key);
            // Three iron plated blocks deep before it, the last on what holds them.
            var s = new GalHack.Structures.Structure(game.Zone.Data.Catalogue) { Name = "Stripped" };
            GalHack.Structures.Block Make(string id) => GalHack.Structures.Building.Make(s, s.Catalogue.Type(id));
            for (int z = 0; z < 3; z++) s.Set(new GalHack.Structures.Int3(0, 0, -z), Make("iron-plated"));
            if (whose != Claim.None) s.SetCore(new GalHack.Structures.Int3(0, -1, -2), GalHack.Structures.Building.Make(s, s.Catalogue.CoreType), whose);
            else s.Set(new GalHack.Structures.Int3(0, -1, -2), Make("combat-plated"));
            s.DirtyChunks.Clear();
            Vessel hull = Vessel.SpawnBase(game.Zone, s, (spot + Vector3.Forward * 0.5f).ToNumerics(), 0f);
            float full = s.Get(GalHack.Structures.Int3.Zero).Hp, whole = 3f * full;
            foreach (int x in seat.Drive.Wait(5)) yield return x;
            float Left() => Enumerable.Range(0, 3).Sum(z => s.Get(new GalHack.Structures.Int3(0, 0, -z)).Hp);
            Bill had = v.Storage.Contents.Clone();
            int ticks = 0;
            for (; ticks < 60 * (tool == "drill-t1" ? 12 : 25) && Left() > 0.01f; ticks++)
            {
                v.Power.ChargeMJ = v.Power.CapacityMJ;
                v.Bar.Fire(game.Local, game.Arms, 1f / 60f, true, false);
                yield return 0;
            }
            Bill got = v.Storage.Contents.Minus(had), bill = GalHack.Items.Bridge.BuildingBridge.BillOf(game.Zone.Data.Items, s, Make("iron-plated"));
            float share = (whole - Left()) / full;
            string gave = game.Zone.Data.Items.Describe(got);
            var worn = bill.Select(kv => (kv.Key, Due: kv.Value * share, Got: got[kv.Key])).ToList();
            if (tool == "drill-t1") Check(share > 0.05f && worn.All(w => w.Got == 0), $"a drill on {name} takes its blocks' hit points ({share:F2} of a block in {ticks / 60f:F0} s) and keeps nothing ('{gave}')");
            else Check(share > 2.9f && worn.All(w => MathF.Abs(w.Got - w.Due) <= 1f),
                $"a ship's laser on {name} brings all its blocks' components into its hold ({share:F2} blocks in {ticks / 60f:F1} s: {string.Join(", ", worn.Select(w => $"{w.Got} of {w.Due:F1} {w.Key}"))})");
            game.Zone.Remove(hull);
            game.Zone.Remove(v);
            foreach (int x in seat.Drive.Wait(5)) yield return x;
        }
    }

    static Vector3 V(Int3 c) => new(c.X, c.Y, c.Z);

    /// <summary>A rig with its tool's lens <see cref="Off"/> before a point of a face, looking straight into it, its slot picked.</summary>
    static Vessel Before(Game.Game game, string tool, Vector3 face, Vector3 way, out string key)
    {
        var size = game.Zone.Data.Catalogue.Type(tool).Size;
        float heading = MathF.Atan2(way.X, way.Z);
        var lens = new Vector3(-(size.X / 2) + (size.X - 1) * 0.5f, 1f + (size.Y - 1) * 0.5f, -0.5f);
        Vessel v = ToolHarmTest.Rig(game, tool, face + way * Off - lens.Rotated(Vector3.Up, heading), heading, out key);
        v.Bar.Picked.Add(key);
        return v;
    }

    /// <summary>What a rig's tool meets that is no wall, asked as the tool asks, or null.</summary>
    static string InTheWay(Game.Game game, Vessel v, string tool, Int3 way, float reach)
    {
        var size = game.Zone.Data.Catalogue.Type(tool).Size;
        Vector3 from = v.ToWorld(new System.Numerics.Vector3(-(size.X / 2) + (size.X - 1) * 0.5f, 1f + (size.Y - 1) * 0.5f, -0.5f)) + V(way) * -0.05f;
        return game.Arms.Sweep(from.ToNumerics(), (from - V(way) * reach).ToNumerics(), v, game.Local.Id, 0f, out ShotHit hit) && hit.Kind is HitKind.Creature or HitKind.Person or HitKind.Player ? $"{hit.Kind} {hit.Thing}" : null;
    }

    /// <summary>The place's cell a rig's tool meets now, or null.</summary>
    static Int3? Met(Game.Game game, Vessel v, string tool, Int3 way, float reach)
    {
        var size = game.Zone.Data.Catalogue.Type(tool).Size;
        Vector3 from = v.ToWorld(new System.Numerics.Vector3(-(size.X / 2) + (size.X - 1) * 0.5f, 1f + (size.Y - 1) * 0.5f, -0.5f)) + V(way) * -0.05f;
        return game.Zone.Look(from, -V(way), reach, Mask.Solid, out LookHit hit) && hit.Collider is { } solid
            && game.Zone.Places.Resolve(solid, hit.Point, hit.Normal, out PoiPlaces.Hit h, hit.Shape) && h.Piece == null && h.Door == null ? h.Cell : null;
    }

    /// <summary>
    /// A plain block of a place's outside, high enough for a rig to stand off it, whose face a ray from open air meets; with what stands in line
    /// behind it within so many metres worth two whole items at least (0: whatever is there).
    /// </summary>
    bool Outside(Game.Game game, Place place, HashSet<Int3> used, float deep, out Int3 cell, out Int3 way)
    {
        BlockGrid g = place.Inst.Blocks;
        foreach (Int3 c in g.Cells().Where(c => g.Get(c) is { Type: BlockType.Cube } b && game.Zone.Places.Yield(b) != null && !used.Contains(c)).OrderBy(_ => Rolled.Next()))
            foreach (Dir d in Dirs.Horizontal)
            {
                Int3 v = d.Vec();
                if (Enumerable.Range(1, 8).Any(i => !g.Get(new Int3(c.X + v.X * i, c.Y, c.Z + v.Z * i)).IsAir)) continue;
                if (deep > 0f && Enumerable.Range(0, (int)deep).Select(i => g.Get(new Int3(c.X - v.X * i, c.Y, c.Z - v.Z * i))).Where(b => !b.IsAir)
                    .SelectMany(b => game.Zone.Places.Yield(b) ?? new()).GroupBy(y => y.Key).Select(y => y.Sum(n => n.Value)).DefaultIfEmpty(0).Max() < 2) continue;
                Vector3 face = place.WorldOf(c) + V(v) * 0.5f, from = face + V(v) * 8f;
                if (game.Zone.Grounds.Natural(from.X, from.Z) > from.Y - 1.5f || used.Any(u => u.Manhattan(c) < 8)) continue;
                if (!game.Zone.Look(from, -V(v), 9f, Mask.Solid, out LookHit hit) || hit.Collider is not { } solid
                    || !game.Zone.Places.Resolve(solid, hit.Point, hit.Normal, out PoiPlaces.Hit h, hit.Shape) || h.Piece != null || h.Door != null || h.Cell != c) continue;
                (cell, way) = (c, v);
                return true;
            }
        (cell, way) = (default, default);
        return false;
    }
}
