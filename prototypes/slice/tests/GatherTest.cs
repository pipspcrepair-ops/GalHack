using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Plants;
using GalHack.Testing;
using Godot;
using Planets.Gen;
using Slice.Game;
using Slice.Surface;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// What the Sleeper tool gives, each check set up where it begins. On a fresh world, the Sleeper tool given (printed): on the
/// toolbar it is in hand and shows in the first-person hands;
/// in the bunker the sleeper wakes in, a blast at its wall takes the block it meets back to the bag whole, and on its floor the
/// tool is on the floor's block, not the ground under it. On bare flat ground, a pulse wears the ground without taking a cell, held
/// it sinks a cell at a time, and the plasma drill (given, printed) takes more in the same time. Beside an ore rock, the tool takes
/// its few pulses of ore, then it breaks and the tool digs on through. Then the sleeper stood on the ground beside a deposit of each ore every
/// planet holds (of the twelve nearest the tool can dig, anywhere on the world, the shallowest on gentle ground): the tool digs it,
/// and the bag gains that kind's own ore, every cell taken paying its whole share (then taken out of the bag again, printed). The
/// nearest iron deposit on the compass, dug out at once (printed), leaves it. Then beside a plant: cut down, it gives
/// biomass. Weather calm, creatures held still and the sleeper's health kept full (printed).
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/GatherTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class GatherTest : FocusScene
{
    protected override double WatchdogMinutes => 15;

    Game.Game _game;

    /// <summary>Set-up (printed): the sleeper's health kept full (the cold of an ice cap, a slip into a pit): this is about the tool.</summary>
    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);
        if (_game != null && IsInstanceValid(_game) && _game.Suit is { } suit && !suit.Dead) suit.Vitals.Health = suit.Sim.Data.Vitals.Health.Max;
    }

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        Quiet(_game);
        GD.Print("  (set-up: the sleeper's health kept full)");
        foreach (int x in ToolInHand(Play)) yield return x;
        foreach (int x in Play.Drive.Wait(10)) yield return x;
        Check(_game.Pack.Hand == Slice.Items.HandKind.Tool && _game.Hands.Visible, "its toolbar key puts the Sleeper tool in hand, and it shows in the first-person hands");
        foreach (int x in Bunker()) yield return x;
        foreach (int x in Ground()) yield return x;
        foreach (int x in OreRock()) yield return x;
        foreach (DepositKind kind in DepositFinder.Kinds)
            foreach (int x in DigDeposit(kind)) yield return x;
        foreach (int x in Compass()) yield return x;
        foreach (int x in Plant()) yield return x;
        _game.QueueFree();
        yield return 0;
    }

    /// <summary>In the bunker: its blocks are the sleeper's, so a blast takes the one it meets back to the bag whole; on its floor the tool works the floor's block.</summary>
    IEnumerable<int> Bunker()
    {
        Slice.Start.Bunker b = _game.Bunker;
        foreach (int x in Play.Drive.WalkTo(TestRows.LockerStand(b.Ruin, Slice.Start.Bunker.LockerOf(_game.PodOf(_game.Local))), 0.4f, 15f)) yield return x;
        int blocks = b.Ruin.Structure.BlockCount, bolts = _game.Shots.LightningBolts, whole = _game.Tool.TakenWhole;
        Vector3 wall = b.At(new Vector3(3.25f, 1.4f, 1.25f)); // the side wall past the lockers, by the pods
        Bill bag = _game.Pack.Storage.Contents;
        foreach (int x in Play.ShootAt(() => wall)) yield return x;
        foreach (int x in Play.Drive.Wait(20)) yield return x;
        var back = _game.Pack.Storage.Contents.Where(kv => kv.Value > bag[kv.Key]).Select(kv => kv.Key).ToList();
        Check(_game.Shots.LightningBolts > bolts && _game.Tool.TakenWhole == whole + 1 && b.Ruin.Structure.BlockCount == blocks - 1 && back.Count == 1,
            $"a blast inside the bunker: lightning at its wall, and the block it met back in the bag whole ({string.Join(", ", back)}; {blocks - b.Ruin.Structure.BlockCount} blocks gone)");
        foreach (int x in Play.Tool(Slice.Player.ToolMode.Gather)) yield return x;
        foreach (int x in Play.Drive.LookAt(b.At(new Vector3(0f, 0.25f, -1.5f)), 8)) yield return x;
        Check(_game.Tool.OnBlock && _game.Tool.OnStructure, $"the tool on the bunker's floor is on its block, not the ground under it ('{_game.Tool.TargetLabel}')");
    }

    /// <summary>Beside the shallowest of the nearest deposits of a kind (the sleeper stood on the ground there): the tool digs it, and the bag gains its ore.</summary>
    IEnumerable<int> DigDeposit(DepositKind kind)
    {
        ItemDef ore = _game.Tool.OreOf(kind);
        if (ore == null) { Fail($"a {kind} deposit gives no item the tool can give"); yield break; }
        // The whole world over (ice lies only in the cold, which can be far from a temperate start).
        float world = (float)Math.Max(_game.Zone.Planet.Width, _game.Zone.Planet.Height);
        // Of the nearest still holding ore (a dig at another kind can take an overlapping body's) and not over a cave's mouth or a pit, one on gentle ground first (on a mountainside the walker slides off what it digs), then the shallowest.
        float Rough(Vector3 at) => Enumerable.Range(0, 8).Max(k => MathF.Abs(_game.Zone.Grounds.Natural(at.X + MathF.Cos(k * 0.785f) * 4f, at.Z + MathF.Sin(k * 0.785f) * 4f) - _game.Zone.Grounds.Natural(at.X, at.Z)));
        var near = Play.Deposits(kind, world).Where(at => Play.NearestOre(at, at, kind) != null).DistinctBy(at => ((int)at.X / 8, (int)at.Z / 8)).Take(12)
            .OrderBy(at => Play.Hollowed(_game.Zone.Grounds.NaturalAt(at.X, at.Z), 4f)).ThenBy(at => Rough(at) > 1.5f).ThenBy(at => _game.Zone.Grounds.Natural(at.X, at.Z) - at.Y).ToList();
        if (near.Count == 0) { new Wanted($"{kind} deposit the tool can dig anywhere on the world").Lacked(World.ToString()); yield break; }
        int per = _game.Zone.Data.Rules.Materials.OrePerCell;
        string[] ores = DepositFinder.Kinds.Select(_game.Tool.OreOf).OfType<ItemDef>().Select(i => i.Id).Distinct().ToArray();
        int All() => ores.Sum(id => _game.Tool.Gathered.GetValueOrDefault(id));
        int own = _game.Tool.Gathered.GetValueOrDefault(ore.Id), all = All(), cells = _game.Tool.OreCells, tell = _game.Tool.TellOre;
        Vector3 at = near[0];
        // A dig the walker can't keep at (it slid off into its own pit, out of reach) is no measure of the yield: the next deposit, three at most.
        for (int tried = 0; tried < Math.Min(3, near.Count) && _game.Tool.OreCells - cells < 2; tried++)
        {
            at = near[tried];
            if (tried > 0)
            {
                Vector3 feet = _game.Survivor.WorldFeet, ore0 = Play.NearestOre(at, _game.Survivor.WorldEye(), kind) ?? at;
                GD.Print($"  (the dig at the {kind} deposit stalled after {_game.Tool.OreCells - cells} cells, the feet at {feet}, {feet.DistanceTo(ore0):F1} m from its nearest ore at {ore0}, {_game.Zone.Grounds.Natural(feet.X, feet.Z) - feet.Y:F1} m under the ground, on floor {_game.Survivor.Body.OnFloor}: the next one)");
            }
            // On solid ground beside it (a cave's mouth or a pit there drops the sleeper out of reach).
            Vector3 stand = new[] { 2.5f, 3.5f }.SelectMany(r => Enumerable.Range(0, 8).Select(k => at + new Vector3(MathF.Cos(k * 0.785f), 0f, MathF.Sin(k * 0.785f)) * r))
                .FirstOrDefault(p => !Play.Hollowed(_game.Zone.Grounds.NaturalAt(p.X, p.Z), 1.5f), at + new Vector3(2.5f, 0f, 0f));
            foreach (int x in StandAt(_game, stand)) yield return x;
            // Put down past the world's seam, the sleeper is wrapped round to its own side: the deposit's copy on that side.
            at = _game.Zone.Planet.NearestCopy(at, _game.Survivor.WorldFeet);
            foreach (int x in Play.Tool(Slice.Player.ToolMode.Gather)) yield return x;
            // Ten cells' worth: the cells only partly worn round those taken pay their share too, and over ten cells they are too few
            // to make up for a cell paying less than its whole yield.
            // A minute and a half at most: a dig the walker keeps sliding away from is the next deposit's to stand in for.
            int ticks = 0;
            foreach (int x in Play.DigOut(at, kind, _game.Pack[ore.Id] + 10 * per))
            {
                if (++ticks > 90 * 60) break;
                yield return x;
            }
            _game.Controls.ReleaseAll();
        }
        (own, all, cells, tell) = (_game.Tool.Gathered.GetValueOrDefault(ore.Id) - own, All() - all, _game.Tool.OreCells - cells, _game.Tool.TellOre - tell);
        Check(own > 0 && cells >= 2 && all >= cells * per + tell,
            $"beside a {kind} deposit ({_game.Zone.Grounds.Natural(at.X, at.Z) - at.Y:F1} m down), the tool digs it: +{own} {ore.Id} in the bag; {cells} ore cells taken at {per} a cell and {tell} off its rock, +{all} ore in all");
        // Set-up: the dug ore and stone out of the bag again, so it never fills over the eleven kinds.
        foreach (string id in ores.Append("stone")) if (_game.Pack[id] > 0) _game.Pack.Remove(id, _game.Pack[id]);
        GD.Print("  (set-up: the ore and stone dug taken out of the bag)");
    }

    /// <summary>
    /// The suit's ore scanner on the compass: the nearest iron deposit's label, and that deposit dug out (set-up, printed: every
    /// iron cell of its body taken at once): its label leaves the compass, the next nearest in its place if there is one in reach.
    /// </summary>
    IEnumerable<int> Compass()
    {
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        Vector3 feet = _game.Survivor.WorldFeet;
        var shown = _game.Local.Deposits.Near(_game.Survivor.Zone, feet).Where(d => d.kind == "iron").Select(d => d.at).ToList();
        if (shown.Count == 0) { new Wanted("iron label on the compass").Lacked(World.ToString()); yield break; }
        Vector3 at = shown[0];
        var store = _game.Zone.Planet.Terrain.Store;
        var cells = new List<TerrainDigging.Terrain.Int3>();
        for (int y = -6; y <= 6; y++)
        for (int z = -6; z <= 6; z++)
        for (int x = -6; x <= 6; x++)
        {
            var cell = new TerrainDigging.Terrain.Int3((int)MathF.Floor(at.X) + x, (int)MathF.Floor(at.Y) + y, (int)MathF.Floor(at.Z) + z);
            if (store.MaterialAt(cell) == TerrainDigging.Terrain.CellMaterial.Ore && _game.Zone.Planet.Source.OreKindAt(cell) == DepositKind.Iron) cells.Add(cell);
        }
        _game.Zone.Edits.DigCells(cells);
        GD.Print($"  (set-up: the iron deposit on the compass dug out: {cells.Count} cells taken)");
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        var after = _game.Local.Deposits.Near(_game.Survivor.Zone, _game.Survivor.WorldFeet).Where(d => d.kind == "iron").Select(d => d.at).ToList();
        Check(cells.Count > 0 && after.All(a => a.DistanceTo(at) > 1f),
            $"a deposit dug out drops off the compass: the iron label at {feet.DistanceTo(at):F0} m gone{(after.Count > 0 ? $", the next at {feet.DistanceTo(after[0]):F0} m" : ", none other in reach")}");
    }

    /// <summary>
    /// On bare flat ground (the sleeper stood there, every plant within 4 m of the two spots worked felled, printed): a pulse of the
    /// beam wears the ground without taking a cell; held, it sinks the ground a cell at a time; and the plasma drill (given, printed)
    /// takes more of the same ground in the same time.
    /// </summary>
    IEnumerable<int> Ground()
    {
        foreach (int x in StandAt(_game, Play.FlatSpot(_game.Start, 40f, Rolled.Next(6), span: 12f))) yield return x;
        Vector3 feet = _game.Survivor.WorldFeet, fwd = new Vector3(0f, 0f, -1f).Rotated(Vector3.Up, _game.Survivor.Yaw), side = fwd.Cross(Vector3.Up);
        // Near enough that the look goes down into the hole it makes: from 4 m off it passed over the hole, on to ground past the tool's reach.
        Vector3 a = _game.Zone.Grounds.NaturalAt(feet.X + fwd.X * 1.8f - side.X * 1.8f, feet.Z + fwd.Z * 1.8f - side.Z * 1.8f);
        Vector3 b = _game.Zone.Grounds.NaturalAt(feet.X + fwd.X * 2.6f + side.X * 3f, feet.Z + fwd.Z * 2.6f + side.Z * 3f);
        int felled = 0;
        foreach (Vector3 spot in new[] { a, b })
            foreach (var plant in _game.Zone.Streamer.FloraNear(spot, 4f).ToList())
                if (_game.Zone.Fell(plant.Id, plant.Root)) felled++;
        GD.Print($"  (set-up: {felled} plants felled round the ground to work)");
        foreach (int x in Play.Tool(Slice.Player.ToolMode.Gather)) yield return x;
        var store = _game.Zone.Planet.Terrain.Store;
        int before = store.RemovedCount, worn = _game.Tool.ChippedCells;
        foreach (int x in Play.Drive.HoldPrimary(a, 2)) yield return x;
        Check(store.RemovedCount == before && _game.Tool.ChippedCells > worn, $"one pulse of the beam wears the ground without taking a cell ({store.RemovedCount - before} cells gone, {_game.Tool.ChippedCells - worn} worn)");
        // Soil goes in a second, bare rock takes a few: how long depends on what this world has underfoot.
        int held = 0;
        for (; held < 6 && store.RemovedCount == before; held++)
            foreach (int x in Play.Drive.HoldPrimary(a, 60)) yield return x;
        int mid = store.RemovedCount - before;
        foreach (int x in Play.Drive.HoldPrimary(a, 200)) yield return x;
        int late = store.RemovedCount - before;
        Check(mid > 0 && late > mid, $"held, the beam sinks the ground a cell at a time: {mid} cells after {held} s, {late} after 3.3 s more");

        _game.Pack.Add("plasma-drill", 1);
        GD.Print("  (set-up: a plasma drill given)");
        int slot = Enumerable.Range(0, Slice.Items.PlayerInventory.ToolbarSlots).First(i => _game.Pack.Grid[i].IsEmpty);
        foreach (int x in Play.ToToolbar("plasma-drill", slot)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        foreach (int x in Play.Select(slot)) yield return x;
        bool inHand = _game.Pack.Hand == Slice.Items.HandKind.Tool;
        int plain = store.RemovedCount;
        foreach (int x in Play.Drive.HoldPrimary(b, 60 * held)) yield return x;
        int fast = store.RemovedCount - plain;
        Check(inHand && fast > mid * 1.4f, $"the plasma drill, in hand as a tool, gathers faster: {fast} cells of the same ground in {held} s against {mid} for the Sleeper tool");
        foreach (int x in Play.Tool(Slice.Player.ToolMode.Gather)) yield return x;
    }

    /// <summary>
    /// Beside an ore rock (the sleeper stood 2.5 m from the nearest of the six nearest deposits anywhere with an outcrop whose
    /// boulders the tool can be put on): held on it, the tool takes its ore, <see cref="Slice.Player.SleeperTool.TellOrePerPulse"/> a pulse for the
    /// pulses it has left (at most <see cref="Slice.Player.SleeperTool.TellPulses"/>), into the bag; then the rock breaks and the
    /// tool digs on through.
    /// </summary>
    IEnumerable<int> OreRock()
    {
        var planet = _game.Zone.Planet;
        var source = planet.Source;
        Vector3 from = _game.Start;
        // An outcrop: its boulders are solid (scree is pebbles, a fracture a crack in the ground).
        float reach = (float)Math.Max(planet.Width, planet.Height);
        var rocks = planet.Map.Deposits.InRect(from.X - reach, from.Z - reach, from.X + reach, from.Z + reach)
            .Where(d => PlanetSurface.Infra.InfraLayer.TellOf(d) == GalHack.Deco.DecoTellKind.Outcrop && _game.Tool.OreOf(d.Kind) != null && PlanetSurface.Infra.InfraLayer.HasTell(planet, d)
                && source.StampWeight(Mathx.WrapX(d.X, planet.Width), Mathx.Wrap(d.Y, planet.Height)) <= 0f
                && !source.WaterSurfaceAt(Mathx.WrapX(d.X, planet.Width), Mathx.Wrap(d.Y, planet.Height), out _))
            .DistinctBy(d => (d.X, d.Y)) // (a search the world over meets each deposit once a wrap)
            .Select(d => (d, at: planet.NearestCopy(new Vector3((float)d.X, from.Y, (float)d.Y), from)))
            .OrderBy(r => r.at.DistanceTo(from)).Take(6).ToList();
        var wanted = new Wanted("outcrop the tool can be put on, of the six nearest on the world", Math.Max(1, rocks.Count));
        for (int i = 0; wanted.Again; i++)
        {
            if (i >= rocks.Count) { wanted.Lacked(World.ToString()); continue; }
            var (d, at) = rocks[i];
            Vector3 toward = new Vector3(from.X - at.X, 0f, from.Z - at.Z);
            foreach (int x in StandAt(_game, at + (toward.LengthSquared() < 0.01f ? Vector3.Right : toward.Normalized()) * 2.5f)) yield return x;
            foreach (int x in Play.Tool(Slice.Player.ToolMode.Gather)) yield return x;
            // Its solid boulders lie round the deposit's middle: looked over till the tool is on one.
            float radius = GalHack.Terrain.PlanetTerrainSource.OreRadius(d);
            Vector3? aim = null;
            foreach (Vector2 spot in new[] { Vector2.Zero }.Concat(Enumerable.Range(0, 16).Select(k => Vector2.FromAngle(k / 2 * MathF.PI / 4f) * radius * (k % 2 == 0 ? 0.5f : 1f))))
            {
                Vector3 look = _game.Zone.Grounds.NaturalAt(at.X + spot.X, at.Z + spot.Y) + Vector3.Up * 0.35f;
                foreach (int x in Play.Drive.LookAt(look, 3)) yield return x;
                foreach (int x in Play.Drive.Wait(1)) yield return x;
                if (_game.Tool.OnTell) { aim = look; break; }
            }
            if (aim == null) { wanted.Lacked($"{World}, the rock at {at}"); continue; }
            wanted.Have();
            Deposit rock = _game.Tool.Tell.Value; // deposits overlap: the one the tool is really on
            string ore = _game.Tool.OreOf(rock.Kind).Id;
            int left = _game.Tool.TellLeft(rock), before = _game.Tool.TellOre, pack = _game.Pack[ore], all = left * Slice.Player.SleeperTool.TellOrePerPulse;
            foreach (int x in Play.Drive.HoldPrimary(aim, 600, () => _game.Tool.TellOre - before >= all)) yield return x;
            // Broken, its boulders go from where the tool was on them (their tile is rebuilt without them, within a few seconds); the ore
            // body under an outcrop is dug on into, so the bag can take more than the rock's own.
            Vector3 eye = _game.Survivor.WorldEye();
            bool Stands() => _game.Zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(eye, eye + (aim.Value - eye) * 1.3f, GalHack.Physics.Layers.World | GalHack.Physics.Layers.Props)) is { Count: > 0 } hit
                && hit["collider"].AsGodotObject() is Node solid && _game.Zone.Infra.IsAncestorOf(solid);
            int ticks = 0;
            for (; ticks < 180 && Stands(); ticks++) yield return 0;
            Check(_game.Tool.TellOre - before == all && _game.Pack[ore] - pack >= all && ticks < 180,
                $"an ore rock breaks down under the tool: its own {_game.Tool.TellOre - before} of {all} {ore} over the {left} of {Slice.Player.SleeperTool.TellPulses} pulses it had left (+{_game.Pack[ore] - pack} in the bag), then it is gone ({(ticks < 180 ? $"{ticks / 60f:F2} s on" : "still standing 3 s on")}) and the tool digs on through");
        }
    }

    /// <summary>Beside a plant that isn't a boulder (the sleeper stood on the ground 1.5 m from it): cut down with the tool, it gives biomass.</summary>
    IEnumerable<int> Plant()
    {
        // Three flat spots looked round; where nothing of the world's own grows by any (a cold world's plants stand far apart), its lightest tree stood for it.
        const int Own = 3;
        Herbarium book = _game.Zone.Planet.Palette.Flora.Book;
        int bare = 0;
        var wanted = new Wanted("plant to cut within 40 m of a flat spot", Own + 1);
        for (int roll = 0; wanted.Again; roll++)
        {
            Vector3 spot;
            if (roll < Own)
            {
                spot = Play.FlatSpot(_game.Start, 30f + 60f * roll, Rolled.Next(6));
                foreach (int x in StandAt(_game, spot)) yield return x;
            }
            else
            {
                List<Grove.Kind> kinds = Grove.Kinds(_game);
                if (kinds.Count == 0)
                {
                    wanted.Lacked($"{World}, at {_game.Survivor.WorldFeet}, no trees on it: {string.Join(", ", book.Plants.Select(p => p.Family).Distinct())}");
                    continue;
                }
                (spot, Vector3 way) = Grove.Strip(_game, 12f, 4f);
                List<Grove.Stood> tree = Grove.Plant(_game, new[] { (spot + way * 6f, kinds[0]) });
                foreach (int x in StandAt(_game, spot)) yield return x;
                bool stands = false;
                foreach (int x in Grove.Wait(_game, tree, 3f, () => { }, r => stands = r)) yield return x;
                GD.Print($"  (setup: none of its own by {Own} flat spots; a {kinds[0]} stood at {tree[0].Root}, standing {stands})");
            }
            Vector3 feet = _game.Survivor.WorldFeet;
            var plant = _game.Zone.Streamer.FloraNear(feet, 40f)
                .Where(p => !SurfaceZone.IsBoulder(p.Kind) && p.Root.Y > 0.6f && MathF.Abs(p.Root.Y - feet.Y) < 3f && !_game.Zone.Planet.Felled.Contains(p.Id))
                .OrderBy(p => p.Root.DistanceTo(feet)).FirstOrDefault();
            if (book.Barren && (plant.Id != 0 || ++bare == Own))
            {
                Check(plant.Id == 0, $"on a world where nothing grows, no plant stands by any of its flat spots ({(plant.Id == 0 ? $"{bare} looked round" : $"a {plant.Kind} at {plant.Root}")})");
                yield break;
            }
            if (plant.Id == 0) { wanted.Lacked($"{World}, at {spot}"); continue; }
            wanted.Have();
            Vector3 away = new Vector3(feet.X - plant.Root.X, 0f, feet.Z - plant.Root.Z);
            away = away.LengthSquared() < 0.01f ? Vector3.Right : away.Normalized();
            foreach (int x in StandAt(_game, plant.Root + away * 1.5f)) yield return x;
            foreach (int x in Play.Tool(Slice.Player.ToolMode.Gather)) yield return x;
            int biomass = _game.Pack["biomass"], cut = _game.Tool.PlantsCut;
            Vector3 aim = plant.Root + Vector3.Up * MathF.Min(0.9f, 0.5f * plant.Scale);
            foreach (int x in Play.Drive.HoldPrimary(aim, 1500, () => _game.Zone.Planet.Felled.Contains(plant.Id))) yield return x;
            foreach (int x in Play.Drive.Wait(20)) yield return x;
            Check(_game.Zone.Planet.Felled.Contains(plant.Id) && _game.Tool.PlantsCut > cut && _game.Pack["biomass"] > biomass,
                $"beside a plant ({plant.Kind}), the tool cuts it down: +{_game.Pack["biomass"] - biomass} biomass in the bag");
        }
    }
}
