using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using PhysicsSandbox.Bridges;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// Our own things left round another star's world (<c>--part=ours</c>): a ship never harmed and a base on the ground; and after a fight, a ship shot up,
/// one with its core shot out, and the piece a hit cut off the first. Their system is put away and entered again: each is there as it was left.
/// And a wreck with more in it than it holds: what lies spilled round it is there once, not once more every time its orbit is made.
/// </summary>
public partial class ClaimedWreckTest
{
    /// <summary>STAGING, printed: every wreck's hold rolled far past what it takes, so some of it is spilled.</summary>
    static void Overfill()
    {
        foreach (string grade in OrbitRules.Shared.Wrecks.Loot.Keys.ToList())
            OrbitRules.Shared.Wrecks.Loot[grade] = new() { new[] { System.Text.Json.JsonSerializer.SerializeToElement("iron-bar"), System.Text.Json.JsonSerializer.SerializeToElement(2000000), System.Text.Json.JsonSerializer.SerializeToElement(2000000) } };
        GD.Print("  (set-up: every wreck's hold rolled 2,000,000 iron bars a roll)");
    }

    /// <summary>A small base of ours standing on a world's ground, in the middle of its map.</summary>
    static Vessel Stand(SurfaceZone ground)
    {
        Catalogue cat = ground.Data.Catalogue;
        var s = new Structure(cat) { Name = "Base left there", Mode = CoreMode.Base };
        for (int x = 0; x < 5; x++) for (int z = 0; z < 5; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(2, 1, 2), Building.Make(s, cat.CoreType), GalHack.Claims.Claim.Sleepers);
        s.DirtyChunks.Clear();
        float cx = (float)ground.Planet.Width / 2f, cz = (float)ground.Planet.Height / 2f;
        float highest = Enumerable.Range(0, 36).Max(i => ground.Grounds.Natural(cx + i % 6, cz + i / 6));
        return Vessel.SpawnBase(ground, s, new N.Vector3(cx, highest + 0.2f, cz), 0f);
    }

    (int Bags, int Items) Spilled() => (_game.Orbit.Loot.All.Count(), _game.Orbit.Loot.All.Sum(l => l.Storage.Contents.Total));

    IEnumerable<int> Ours(int home, int star, PlanetSurface.Skies.Orbiter round)
    {
        SurfaceZone orbit = _game.Orbit;
        var bags = Spilled();
        GD.Print($"  (set-up: {bags.Bags} bags of {bags.Items} items lie spilled; the wrecks' holds: {string.Join(", ", orbit.Vessels.Where(w => w.IsWreck).Select(w => $"{w.Name} {w.Storage.UsedSu:F0} of {w.Storage.CapacitySu:F0} SU"))})");
        Vessel Ship(Vector3 off)
        {
            Structure plan = TestRows.Ours(Blueprint.Load(System.IO.File.ReadAllText(GameData.Own("data/blueprints/starter.gbp")), orbit.Data.Catalogue, out _));
            return Vessel.Spawn(orbit, plan, _game.Survivor.WorldFeet.ToNumerics() + new N.Vector3(off.X, off.Y, off.Z), 0f, landed: false);
        }
        IEnumerable<int> Shoot(Vessel v, Int3 cell)
        {
            v.Hits.Shot(cell, v.ToWorld(StructureBridge.CellCenter(v.Structure, cell)).ToNumerics(), N.Vector3.UnitY, 1e7f, DamageType.Kinetic);
            foreach (int x in _drive.Wait(5)) yield return x;
        }

        Vessel shot = Ship(new(0f, 120f, 0f)), dark = Ship(new(60f, 120f, 0f)), whole = Ship(new(-60f, 120f, 0f)), stands = Stand(((OrbitZone)orbit).Home.Surface ?? throw new InvalidOperationException($"SET-UP MISS: {orbit.Name} has no ground under it"));
        foreach (int x in _drive.Wait(30)) yield return x;
        var before = orbit.Vessels.ToList();
        // STAGING: which blocks to shoot is worked out on a copy: first one whose going cuts a piece off, then some more of what is left.
        Structure Copy() => Blueprint.Load(Blueprint.Save(shot.Structure), orbit.Data.Catalogue, out _);
        var cells = shot.Structure.Blocks().Where(b => b.pos != shot.Structure.Core).Select(b => b.pos).ToList();
        Int3? parts = null;
        foreach (Int3 p in cells)
        {
            Structure s = Copy();
            Connectivity.SplitOff(s); // (looked at whole, so what comes next is the block's going)
            s.Clear(p);
            if (!Connectivity.SplitOff(s).Any()) continue;
            parts = p;
            break;
        }
        if (parts is not { } cutting) throw new InvalidOperationException("SET-UP MISS: no one shot cuts a piece off the ship");
        foreach (int x in Shoot(shot, cutting)) yield return x;
        Vessel piece = orbit.Vessels.FirstOrDefault(v => !before.Contains(v));
        int shots = 1;
        foreach (Int3 p in cells.OrderBy(_ => Rolled.Next()))
        {
            if (shots == 8) break;
            if (!shot.Structure.Has(p)) continue;
            foreach (int x in Shoot(shot, p)) yield return x;
            shots++;
        }
        if (shot.Structure.Core == null || piece == null) throw new InvalidOperationException($"SET-UP MISS: after {shots} shots the ship has lost its core, or no piece came off ({piece?.Name})");
        foreach (int x in Shoot(dark, dark.Structure.Core.Value)) yield return x;
        GD.Print($"  (set-up: {shots} shots at the {shot.Name}: {shot.Structure.Count} blocks left, {Building.Refused(shot.Structure).Count} of them against the rules of a new build; a piece of {piece.Structure.Count} blocks off it; a second one's core shot out, {dark.Structure.Count} blocks left)");
        foreach (int x in _drive.Wait(60)) yield return x;
        var left = new[] { (shot, "our ship, shot up"), (dark, "our ship with its core shot out"), (piece, "the piece shot off our ship"),
                (whole, "our ship never harmed"), (stands, "our base on the ground there") }
            .Select(v => (v.Item1.Id, What: v.Item2, Blocks: v.Item1.Structure.Blocks().ToDictionary(b => b.pos, b => v.Item1.Structure.TypeOf(b.block).Id), Core: v.Item1.Structure.Core != null)).ToList();

        foreach (int x in _drive.Harness.FoldTo(home)) yield return x;
        foreach (int x in _drive.Wait(120)) yield return x;
        if (IsInstanceValid(orbit)) throw new InvalidOperationException("SET-UP MISS: the other star's orbit wasn't put away");
        foreach (int x in _drive.Harness.FoldTo(star)) yield return x;
        if (round != null)
        {
            foreach (int x in _drive.Harness.Arrive(Flight.SystemHere.Bodies.First(b => b.Anchor == round.Anchor))) yield return x;
            foreach (int x in _drive.Harness.ToOrbit()) yield return x;
        }
        foreach (int x in _drive.Wait(120)) yield return x;
        foreach (var (id, what, blocks, core) in left)
        {
            var there = _game.Worlds.AllZones().Where(z => z != null && z.IsNodeReady()).SelectMany(z => z.Vessels).Where(v => v.Id == id).ToList();
            Structure s = there.Count == 1 ? there[0].Structure : null;
            Check(s != null && s.BlockCount == blocks.Count && s.Blocks().All(b => blocks.TryGetValue(b.pos, out string t) && t == s.TypeOf(b.block).Id) && (s.Core != null) == core,
                $"{what} is there as it was left when its system is entered again ({there.Count} of it, {s?.BlockCount ?? 0} of {blocks.Count} blocks, a core {s?.Core != null})");
        }
        if (bags.Bags == 0) throw new InvalidOperationException("SET-UP MISS: no wreck here spilled anything");
        var now = Spilled();
        Check(now == bags, $"what a wreck too full spilled lies there once, not spilled again with its orbit made again ({bags.Bags} bags of {bags.Items} items then, {now.Bags} of {now.Items} now)");
    }
}
