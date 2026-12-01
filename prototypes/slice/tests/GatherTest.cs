using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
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
/// tool is on the floor's block, not the ground under it. Then the sleeper stood on the ground beside a deposit of each ore every
/// planet holds (of the twelve nearest the tool can dig, anywhere on the world, the shallowest on gentle ground): the tool digs it,
/// and the bag gains that kind's own ore, every cell taken paying its whole share (then taken out of the bag again, printed). The
/// nearest iron deposit on the compass, dug out at once (printed), leaves it. Then beside a plant: cut down, it gives biomass and
/// organics. Weather calm, creatures held still and the sleeper's health kept full (printed).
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
        foreach (int x in Play.Drive.WalkTo(b.LockerFront, 0.4f, 15f)) yield return x;
        int blocks = b.Ruin.Structure.Count, bolts = _game.Shots.LightningBolts, whole = _game.Tool.TakenWhole;
        Vector3 wall = b.At(new Vector3(3.25f, 1.4f, -1.75f)); // past the lockers on the side wall
        Bill bag = _game.Pack.Storage.Contents;
        foreach (int x in Play.ShootAt(() => wall)) yield return x;
        foreach (int x in Play.Drive.Wait(20)) yield return x;
        var back = _game.Pack.Storage.Contents.Where(kv => kv.Value > bag[kv.Key]).Select(kv => kv.Key).ToList();
        Check(_game.Shots.LightningBolts > bolts && _game.Tool.TakenWhole == whole + 1 && b.Ruin.Structure.Count == blocks - 1 && back.Count == 1,
            $"a blast inside the bunker: lightning at its wall, and the block it met back in the bag whole ({string.Join(", ", back)}; {blocks - b.Ruin.Structure.Count} blocks gone)");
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
        float Rough(Vector3 at) => Enumerable.Range(0, 8).Max(k => MathF.Abs(_game.Zone.GroundAt(at.X + MathF.Cos(k * 0.785f) * 4f, at.Z + MathF.Sin(k * 0.785f) * 4f).Y - _game.Zone.GroundAt(at.X, at.Z).Y));
        var near = Play.Deposits(kind, world).Where(at => Play.NearestOre(at, at, kind) != null).DistinctBy(at => ((int)at.X / 8, (int)at.Z / 8)).Take(12)
            .OrderBy(at => Play.Hollowed(_game.Zone.GroundAt(at.X, at.Z), 4f)).ThenBy(at => Rough(at) > 1.5f).ThenBy(at => _game.Zone.GroundAt(at.X, at.Z).Y - at.Y).ToList();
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
                GD.Print($"  (the dig at the {kind} deposit stalled after {_game.Tool.OreCells - cells} cells, the feet at {feet}, {feet.DistanceTo(ore0):F1} m from its nearest ore at {ore0}, {_game.Zone.GroundAt(feet.X, feet.Z).Y - feet.Y:F1} m under the ground, on floor {_game.Survivor.Body.OnFloor}: the next one)");
            }
            // On solid ground beside it (a cave's mouth or a pit there drops the sleeper out of reach).
            Vector3 stand = new[] { 2.5f, 3.5f }.SelectMany(r => Enumerable.Range(0, 8).Select(k => at + new Vector3(MathF.Cos(k * 0.785f), 0f, MathF.Sin(k * 0.785f)) * r))
                .FirstOrDefault(p => !Play.Hollowed(_game.Zone.GroundAt(p.X, p.Z), 1.5f), at + new Vector3(2.5f, 0f, 0f));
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
            $"beside a {kind} deposit ({_game.Zone.GroundAt(at.X, at.Z).Y - at.Y:F1} m down), the tool digs it: +{own} {ore.Id} in the bag; {cells} ore cells taken at {per} a cell and {tell} off its rock, +{all} ore in all");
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
        var shown = _game.Visor.Deposits.Near(_game.Zone, feet).Where(d => d.kind == "iron").Select(d => d.at).ToList();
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
        var after = _game.Visor.Deposits.Near(_game.Zone, _game.Survivor.WorldFeet).Where(d => d.kind == "iron").Select(d => d.at).ToList();
        Check(cells.Count > 0 && after.All(a => a.DistanceTo(at) > 1f),
            $"a deposit dug out drops off the compass: the iron label at {feet.DistanceTo(at):F0} m gone{(after.Count > 0 ? $", the next at {feet.DistanceTo(after[0]):F0} m" : ", none other in reach")}");
    }

    /// <summary>Beside a plant that isn't a boulder (the sleeper stood on the ground 1.5 m from it): cut down with the tool, it gives biomass and organics.</summary>
    IEnumerable<int> Plant()
    {
        var wanted = new Wanted("plant to cut within 40 m of a flat spot", 3);
        for (int roll = 0; wanted.Again; roll++)
        {
            Vector3 spot = Play.FlatSpot(_game.Start, 30f + 60f * roll, Rolled.Next(6));
            foreach (int x in StandAt(_game, spot)) yield return x;
            Vector3 feet = _game.Survivor.WorldFeet;
            var plant = _game.Zone.Streamer.FloraNear(feet, 40f)
                .Where(p => !SurfaceZone.IsBoulder(p.Kind) && p.Root.Y > 0.6f && MathF.Abs(p.Root.Y - feet.Y) < 3f && !_game.Zone.Planet.Felled.Contains(p.Id))
                .OrderBy(p => p.Root.DistanceTo(feet)).FirstOrDefault();
            if (plant.Id == 0) { wanted.Lacked($"{World}, at {spot}"); continue; }
            wanted.Have();
            Vector3 away = new Vector3(feet.X - plant.Root.X, 0f, feet.Z - plant.Root.Z);
            away = away.LengthSquared() < 0.01f ? Vector3.Right : away.Normalized();
            foreach (int x in StandAt(_game, plant.Root + away * 1.5f)) yield return x;
            foreach (int x in Play.Tool(Slice.Player.ToolMode.Gather)) yield return x;
            int biomass = _game.Pack["biomass"], cut = _game.Tool.PlantsCut;
            double organics = _game.Suit.Kit.Organics;
            Vector3 aim = plant.Root + Vector3.Up * MathF.Min(0.9f, 0.5f * plant.Scale);
            foreach (int x in Play.Drive.HoldPrimary(aim, 1500, () => _game.Zone.Planet.Felled.Contains(plant.Id))) yield return x;
            foreach (int x in Play.Drive.Wait(20)) yield return x;
            Check(_game.Zone.Planet.Felled.Contains(plant.Id) && _game.Tool.PlantsCut > cut && _game.Pack["biomass"] > biomass && _game.Suit.Kit.Organics > organics,
                $"beside a plant ({plant.Kind}), the tool cuts it down: +{_game.Pack["biomass"] - biomass} biomass in the bag, +{_game.Suit.Kit.Organics - organics:F2} kg organics");
        }
    }
}
