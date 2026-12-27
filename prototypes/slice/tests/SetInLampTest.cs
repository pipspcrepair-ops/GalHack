using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The lamp set into a ceiling (T7.39): in place of a ceiling's own blocks, anywhere in it, it keeps the room below airtight, stops what is
/// shot at it from below and is held by the blocks beside it as well as by the one over it; its closed sides take a covering and its glass doesn't; and
/// put up by hand into a gap it turns its glass to the room, whichever side of the gap is aimed at. On a fresh random world.
///
///   ../../.tools/godot/Godot_v4.7.2-stable_mono_win64_console.exe --headless --path . res://tests/SetInLampTest.tscn
/// Args: --seed=N --type=TYPE
/// </summary>
public partial class SetInLampTest : FocusScene
{
    protected override double WatchdogMinutes => 6;

    protected override IEnumerable<int> Scenario()
    {
        var game = new Game.Game { Interactive = false, SkipIntro = true, World = World };
        AddChild(game);
        var drive = new Driver(game);
        var play = new Playthrough(game);
        foreach (int x in drive.UntilPlaying()) yield return x;
        game.Zone.Weather.Bridge.Calm = true;
        game.Zone.Wildlife.Frozen = true;
        Random rand = Rolls.Of(nameof(SetInLampTest));
        Catalogue cat = game.Zone.Data.Catalogue;
        BlockType lamp = cat.Type("light");
        int style = Array.FindIndex(lamp.Styles, l => l.Look == "lamp-set-in");
        int down = Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == Dir.PosY);
        Vector3 site = play.FlatSpot(game.Start, 40f, span: 20f);
        Playthrough.Clearing(game.Zone, site, 40f);

        // A room of random size, one deck over it, its ceiling's cells here and there lamps.
        Int3 size = new(rand.Next(3, 8), rand.Next(2, 5), rand.Next(3, 8));
        var s = new Structure(cat) { Name = "Set-in lamps", Mode = CoreMode.Base };
        var lamps = new List<Int3>();
        for (int x = 0; x <= size.X + 1; x++) for (int y = 0; y <= size.Y + 1; y++) for (int z = 0; z <= size.Z + 1; z++)
        {
            var at = new Int3(x, y, z);
            bool inside = x > 0 && x <= size.X && z > 0 && z <= size.Z;
            if (inside && y > 0 && y <= size.Y) continue;
            bool lit = inside && y == size.Y + 1 && (rand.Next(4) == 0 || (x, z) == (1, 1));
            s.Set(at, lit ? Building.Make(s, lamp, rot: down, style: style) : Building.Make(s, cat.Type("iron-plated")));
            if (lit) lamps.Add(at);
        }
        s.SetCore(new Int3(0, size.Y + 2, 0), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vessel v = Vessel.SpawnBase(game.Zone, s, (site + Vector3.Up * 3f).ToNumerics(), rand.NextSingle() * MathF.Tau);
        game.Survivor.PlaceOutside((site + new Vector3(16f, 0.3f, 12f)).ToNumerics());
        foreach (int x in drive.UntilSettled(30)) yield return x;
        GD.Print($"  (set-up: {Playthrough.Clearing(game.Zone, site, 40f)} more trees and boulders felled round it, streamed in since)"); // (a crown over the site stood inside the room)

        var air = new Int3(1, 1, 1);
        Check(v.Rooms.At(air) is { Sealed: true } room && room.Cells.Count == size.X * size.Y * size.Z, $"a room of {size.X} by {size.Y} by {size.Z} m with {lamps.Count} of its ceiling's blocks lamps set in is airtight ({v.Rooms.At(air)?.Sealed}, {v.Rooms.At(air)?.Cells.Count} m³)");

        int stopped = 0;
        float least = float.MaxValue, most = 0f;
        foreach (Int3 at in lamps)
        {
            Vector3 from = v.ToWorld(new System.Numerics.Vector3(at.X + (rand.NextSingle() - 0.5f) * 0.7f, 1f, at.Z + (rand.NextSingle() - 0.5f) * 0.7f));
            Vector3 up = (v.ToWorld(new System.Numerics.Vector3(at.X, at.Y, at.Z)) - v.ToWorld(new System.Numerics.Vector3(at.X, 0f, at.Z))).Normalized();
            if (!game.Zone.Look(from, up, 40f, Mask.ShotStop, out var hit) || hit.Vessel != v || hit.Cell != at)
            {
                GD.Print($"  (the shot at the lamp at {at} met {(hit.Vessel == v ? $"{hit.Cell}" : hit.Vessel?.Name ?? $"{hit.Thing?.GetType().Name ?? "no thing"} on {(hit.Collider as Node)?.GetPath()}, normal {hit.Normal}")} {hit.Distance:F2} m up, at {hit.Point}; from {from}, up {up})");
                continue;
            }
            stopped++;
            (least, most) = (MathF.Min(least, hit.Distance), MathF.Max(most, hit.Distance));
        }
        float face = size.Y + 1 - 0.5f - 1f;
        Check(stopped == lamps.Count && least > face - 0.02f && most < face + 0.08f, $"a shot from below stops at each lamp set in ({stopped} of {lamps.Count}, met {least:F2} to {most:F2} m up, its face at {face:F2})");

        int held = 0, tried = 0;
        foreach (Dir side in Dirs.All)
        {
            // Alone against one block: held by any side but its glass.
            var one = new Structure(cat) { Name = "One lamp" };
            one.Set(side.Vec(), Building.Make(one, cat.Type("iron-plated")));
            Block b = Building.Make(one, lamp, rot: down, style: style);
            bool holds = Building.Check(one, Int3.Zero, b) == PlaceError.None;
            tried++;
            if (holds == (side != Dir.NegY)) held++;
        }
        Check(held == tried, $"a lamp set in is held by the block over it or beside it, never by its glass ({held} of {tried} sides right)");

        int covered = 0;
        foreach (Dir side in Dirs.All) if (s.SetLining(lamps[0], side, new Lining(LiningKind.Smooth)) == (side != Dir.NegY)) covered++;
        foreach (Dir side in Dirs.All) s.SetLining(lamps[0], side, default);
        Check(covered == 6, $"a lamp set in takes a covering on its closed sides and none on its glass ({covered} of 6 sides right)");

        // By hand, from right under a gap in the ceiling, open above as well: each of its four sides aimed at in turn.
        Int3 gap = lamps[0];
        game.Pack.Add(play.BlockItem("light"), 4);
        GD.Print("  (set-up: four lamps given)");
        foreach (int x in play.BlockToToolbar("light", 7)) yield return x;
        foreach (int x in play.CloseMenu()) yield return x;
        foreach (int x in play.Select(7)) yield return x;
        game.Builder.Pick(lamp, Catalogue.StyledKey(lamp, style));
        s.Clear(gap);
        v.ApplyEdits();
        game.Survivor.PlaceAboard(v, new System.Numerics.Vector3(gap.X, 1f, gap.Z)); // (on the room's floor)
        foreach (int x in drive.Wait(20)) yield return x;
        int right = 0, aimed = 0;
        foreach (Dir side in Dirs.All)
        {
            if (side.Axis() == 1) continue;
            System.Numerics.Vector3 on = gap.ToVector3() + side.Normal() * 0.5f - System.Numerics.Vector3.UnitY * 0.3f;
            foreach (int x in drive.LookAt(v.ToWorld(on), 6)) yield return x;
            foreach (int x in drive.Click()) yield return x;
            foreach (int x in drive.Wait(3)) yield return x;
            if (!s.TryGet(gap, out Block put)) { GD.Print($"  (nothing went into the gap aimed at towards {side}: {game.Builder.Verdict}, at {game.Builder.PlaceCell} from {v.Body.InParentToLocal(game.Survivor.WorldEye().ToNumerics())})"); continue; }
            aimed++;
            if (s.LookOf(put).Look == "lamp-set-in" && Orientations.ToWorld(put.Rot, Dir.PosZ) == Dir.PosY) right++;
            else GD.Print($"  (aimed towards {side} its back went {Orientations.ToWorld(put.Rot, Dir.PosZ)})");
            s.Clear(gap);
            v.ApplyEdits();
            foreach (int x in drive.Wait(3)) yield return x;
        }
        Check(aimed == 4 && right == 4, $"put into a gap in a ceiling by hand it turns its glass to the room, whichever side of the gap is aimed at ({right} of {aimed})");
    }
}
