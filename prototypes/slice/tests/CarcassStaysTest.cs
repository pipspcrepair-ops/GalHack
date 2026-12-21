using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using Slice.Items;
using Slice.Player;
using Slice.Surface;
using Wildlife;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// A body lies where it fell, whoever moves where (T4.1): a walker killed beside the sleeper, who then walks away and back. As the
/// wildlife's patches are laid out again, the body is carried into a new patch as the one it was (by its ID), or, where no patch
/// holds it, kept lying where it fell, its rot going on; walked back to, it is there, as it was, its container (what the body holds)
/// with it all along.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/CarcassStaysTest.tscn
/// </summary>
public partial class CarcassStaysTest : FocusScene
{
    protected override double WatchdogMinutes => 12;

    Game.Game _game;
    Driver _drive;
    WildlifePatch W => _game.Zone.Wildlife;
    readonly string _shots = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--shots="))?.Substring(8);

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        (_game, _drive) = (Play.Game, Play.Drive);
        Quiet(_game);
        SurfaceZone zone = _game.Zone;
        Vector3 Ground(Vector3 at) => at with { Y = zone.Grounds.Natural(at.X, at.Z) };

        // STAGING: open dry ground near the start, the sleeper on it, its patches settled, nothing else living near.
        Vector3 spot = Play.OpenSpot(_game.Start, 60f, 16f);
        foreach (int x in StandAt(spot)) yield return x;
        foreach (Creature c in W.Sim.Creatures.ToList()) W.Sim.Remove(c);

        // A middling walker killed 8 m off: its body lies, holding what it dropped.
        PlanetFauna fauna = CreatureShotTest.FaunaOf(_game);
        var walkers = fauna.Species.Where(s => !s.Flies && s.Rig == RigKind.Legged && !s.Husk && s.Domestic == DomesticKind.None).OrderBy(s => s.Body.Size).ToList();
        Species kind = walkers[walkers.Count / 2];
        Creature dead = W.Sim.Spawn(kind, W.PatchLocal(Ground(spot + new Vector3(8f, 0f, 0f))));
        foreach (int x in _drive.Wait(10)) yield return x;
        W.Sim.Kill(dead, null);
        foreach (int x in _drive.Wait(120)) yield return x;
        ulong id = dead.Born;
        Vector3 fell = Carcass.At(zone, dead), root = W.WorldOf(dead); // (its posed middle; its container lies at its root, as Lootables.BodyAt has it)
        Lootable body = zone.Loot.All.FirstOrDefault(l => l.Creature == dead);
        Bill held = body?.Storage.Contents;
        float rot = dead.DeadTime;
        GD.Print($"  (set-up: a {kind.CommonName} ({kind.Body.Size:F1} m) killed at {fell.X:F0}, {fell.Z:F0}; its body holds {Say(held)})");
        if (body == null) throw new InvalidOperationException($"SET-UP MISS: the {kind.CommonName}'s body has no container (its drops: {Say(held)})");

        Creature Now() => zone.Whose(id) as Creature;
        float Off(Vector3 at) => zone.NearestCopy(at, fell).DistanceTo(fell);
        float BoxOff() => zone.NearestCopy(body.Position, root).DistanceTo(root);
        string Where()
        {
            Creature c = Now();
            return c == null ? $"no creature of its ID in any patch, {W.BodiesLying} bodies lying"
                : $"{(c.Dead ? "dead" : "ALIVE")}, {Off(Carcass.At(zone, c)):F2} m from where it fell, {(c == dead ? "the same object" : "carried")}";
        }
        string Box() => $"its container {(zone.Loot.All.Contains(body) ? $"{BoxOff():F2} m from it, bound to {(body.Creature == null ? "nothing (lying)" : body.Creature == Now() ? "it" : "ANOTHER")}, holding {Say(body.Storage.Contents)}" : "GONE")}";

        // Walked away a step at a time till the patches are laid out again with the body still held: carried across as it was.
        Vector3 away = spot;
        bool carried = false;
        for (int step = 1; step <= 8 && !carried; step++)
        {
            away = spot + new Vector3(0f, 0f, 120f * step);
            foreach (int x in StandAt(away)) yield return x;
            carried = Now() is { } c && c != dead;
        }
        Creature was = Now();
        Check(carried && was.Dead && Off(Carcass.At(zone, was)) < 0.3f && was.MeatLeft == dead.MeatLeft && body.Creature == was && zone.Loot.All.Contains(body) && BoxOff() < 0.5f && body.Storage.Contents.Equals(held),
            $"walked away till the wildlife is laid out again: the body is carried across as the one it was, where it fell, its container with it ({Where()}; {Box()}; the sleeper {away.DistanceTo(spot):F0} m off)");

        // On, far enough that no patch holds the body: it lies on where it fell, kept, and its container stays where it is.
        bool lying = false;
        for (int step = 1; step <= 10 && !lying; step++)
        {
            away = spot + new Vector3(0f, 0f, 300f + 400f * step);
            foreach (int x in StandAt(away)) yield return x;
            lying = Now() == null;
        }
        Check(lying && W.BodiesLying > 0 && zone.Loot.All.Contains(body) && body.Creature == null && BoxOff() < 0.5f,
            $"walked on till no patch holds it: the body is kept lying where it fell, its container where it is ({Where()}; {Box()}; the sleeper {away.DistanceTo(spot):F0} m off)");

        // Back: there it lies, as it was, but rotted on by the time away; its container bound to it, holding what it held.
        foreach (int x in StandAt(spot)) yield return x;
        Creature back = Now();
        Check(back != null && back.Dead && Off(Carcass.At(zone, back)) < 0.3f && back.DeadTime > rot && back.MeatLeft == dead.MeatLeft && back.Harvested == dead.Harvested
                && zone.Loot.All.Contains(body) && body.Creature == back && BoxOff() < 0.5f && body.Storage.Contents.Equals(held),
            $"walked back: the body lies where it fell, the one it was, rotted on while away, its container bound to it holding what it held ({Where()}, {(back == null ? "" : $"{back.DeadTime - rot:F0} s more rotted, ")}{Box()})");

        if (_shots != null)
        {
            Vector3 eye = fell + new Vector3(-6f, 0f, 0f);
            _game.Survivor.PlaceOutside(Ground(eye).ToNumerics() + N.Vector3.UnitY * 0.2f);
            Vector3 to = fell - eye;
            _game.Survivor.Yaw = MathF.Atan2(-to.X, -to.Z);
            _game.Survivor.Pitch = -0.25f;
            foreach (int x in _drive.Wait(30)) yield return x;
            GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_shots, "carcass-stays.png"));
        }
    }

    static string Say(Bill b) => b == null || b.IsEmpty ? "nothing" : string.Join(", ", b.Select(kv => $"{kv.Value} {kv.Key}"));

    /// <summary>STAGING: the sleeper set down here, and held till the wildlife's patches round them are laid out and settled.</summary>
    IEnumerable<int> StandAt(Vector3 at)
    {
        _game.Survivor.PlaceOutside((at with { Y = _game.Zone.Grounds.Natural(at.X, at.Z) }).ToNumerics() + N.Vector3.UnitY * 0.2f);
        int baked = -1, still = 0;
        for (int t = 0; t < 60 * 30 && still < 180; t++)
        {
            still = W.Baked == baked ? still + 1 : 0;
            baked = W.Baked;
            yield return 0;
        }
    }
}
