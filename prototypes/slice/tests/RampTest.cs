using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Structures;
using Godot;
using GalHack.Physics.Engine;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// The open bay frigate's ramp, 6 m long and falling 3 m, its foot 0.4 m over the ground as the ship stands on its heavy landing gear
/// (T7.39): the Rover driven at it goes up into the bay and back down, straight and aslant, slowly and at speed, nothing of it broken.
///
/// The shortcuts, printed: the bay's floor and its ramp stand alone as a base, whole, over cleared flat ground; the Rover set down whole.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/RampTest.tscn   (-Window -Extra '--shots=dir': pictures of the climb)
/// </summary>
public partial class RampTest : FocusScene
{
    protected override double WatchdogMinutes => 12;

    const float Gap = 0.4f; // the ramp's foot over the ground, from the approved drawing
    const int Half = 8, Deep = 24, Run = 6, Top = 3;

    Game.Game _game;
    Driver _drive;

    protected override IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = World };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Harness.Spare(_game, "the subject is the Rover, not the body");
        var play = new Playthrough(_game);
        Vector3 site = play.FlatSpot(_game.Start, 60f, span: 34f);
        GD.Print($"  (set-up: {Playthrough.Clearing(_game.Zone, site, 45f)} trees and boulders felled round {site})");

        // The bay's floor behind (z over 0), the ramp falling ahead of it (z under 0), solid to its foot.
        var cat = _game.Zone.Data.Catalogue;
        var text = new System.Text.StringBuilder("schema galhack.blueprint\nversion 1\nname \"Bay ramp\"\ngrid 1m\nmode base\ngravity on\n");
        for (int k = 0; k < Run; k++)
        {
            int y = Top - 1 - k / 2, z = -1 - k;
            if (y > 0) text.Append($"block {-Half}..{Half - 1} 0..{y - 1} {z} iron-plated\n");
            text.Append($"block {-Half}..{Half - 1} {y} {z} iron-plated {(k % 2 == 0 ? "slope-2-high" : "slope-2-low")}\n");
        }
        text.Append($"block {-Half}..{Half - 1} {Top - 1} 0..{Deep - 1} iron-plated\nblock {Half - 1} {Top} {Deep - 1} core\n");
        Structure plan = Blueprint.Load(text.ToString(), cat, out List<string> errors);
        if (plan == null || errors.Count > 0) throw new InvalidOperationException($"SET-UP MISS: the ramp's blueprint: {string.Join("; ", errors)}");
        // Its foot's gap is over the ground right before it, the highest across its width.
        float ground = Enumerable.Range(-Half, 2 * Half + 1).SelectMany(x => new[] { -7f, -6f, -5f }.Select(z => _game.Zone.Grounds.Top(site.X + x, site.Z + z))).Max();
        Vessel bay = Vessel.SpawnBase(_game.Zone, TestRows.Ours(plan), new N.Vector3(site.X, ground + Gap + 0.5f, site.Z), 0f); // (a cell's middle is its whole number)
        foreach (int x in _drive.Wait(60)) yield return x;
        float foot = bay.ToWorld(new N.Vector3(0f, -0.5f, -Run)).Y, floor = bay.ToWorld(new N.Vector3(0f, Top - 0.5f, 1f)).Y;
        float before = Enumerable.Range(-Half, 2 * Half + 1).Min(x => _game.Zone.Grounds.Top(site.X + x, site.Z - 7f));
        GD.Print($"  (set-up: the ramp's foot {foot - ground:F2} to {foot - before:F2} m over the ground before it, its floor {floor - ground:F2} m)");

        foreach (var (name, throttle, aslant) in new[] { ("at full power", 1f, 0f), ("creeping", 0.25f, 0f), ("aslant", 0.5f, 20f) })
        {
            Vector3 from = new(site.X + (aslant > 0f ? -5f : 0f), 0f, site.Z - (throttle < 0.3f ? 16f : 26f));
            from.Y = _game.Zone.Grounds.Top(from.X, from.Z);
            Structure rover = TestRows.Ours(Blueprint.Load(File.ReadAllText(GameData.Own("data/blueprints/rover.gbp")), cat, out _));
            float heading = MathF.PI - Mathf.DegToRad(aslant); // its nose is -z: toward the ramp and up it
            Vessel v = Vessel.Spawn(_game.Zone, rover, from.ToNumerics() + N.Vector3.UnitY * 3f, heading, true);
            v.Settle();
            v.Storage.Add(v.Power.Rules.Fuels[^1].Id, 40);
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            foreach (int x in _drive.Wait(30)) yield return x;
            if (!_game.Survivor.Sit(v)) throw new InvalidOperationException("SET-UP MISS: the sleeper can't sit in the Rover");
            foreach (int x in _drive.Wait(60)) yield return x;
            int blocks = v.Structure.BlockCount;
            float hull = v.Body.Integrity, rode = v.Body.Position.Y - ground, slowest = float.MaxValue, best = float.MaxValue;
            // Up: the throttle pulsed for less than full, until it is well inside or time is up.
            int t = 0;
            bool shot = false;
            for (; t < 60 * 40 && v.Body.Position.Z < site.Z + 7f; t++)
            {
                if (t % 20 < 20 * throttle) _game.Controls.Hold(Key.W); else _game.Controls.Hold(Key.W, false);
                yield return 0;
                if (v.Body.Position.Z > site.Z - Run - 4f) slowest = MathF.Min(slowest, v.Body.Velocity.Z);
                best = MathF.Min(best, v.Body.Position.Y - Under(v, bay));
                if (shot || v.Body.Position.Z < site.Z - Run - 1f) continue;
                shot = true;
                foreach (int x in Shoot($"{name.Replace(' ', '-')}-ramp", site)) yield return x;
            }
            bool up = v.Body.Position.Z >= site.Z + 7f;
            N.Vector3 stood = v.Body.Position;
            _game.Controls.ReleaseAll();
            foreach (int x in _drive.Wait(180)) yield return x;
            Check(up && v.Structure.BlockCount == blocks && v.Body.Integrity >= hull - 0.01f,
                $"the Rover {name} goes up the ramp into the bay in {t / 60f:F1} s, whole ({(up ? "" : $"STOPPED at {stood.X - site.X:F1}, {stood.Z - site.Z:F1}, ")}{v.Structure.BlockCount} of {blocks} blocks, hull {v.Body.Integrity:F0} of {hull:F0}; "
                + $"it rides {rode:F2} m over the ground, no slower than {slowest:F1} m/s from the foot on, its middle never nearer than {best:F2} m over what is under it)");
            foreach (int x in Shoot($"{name.Replace(' ', '-')}-bay", site)) yield return x;
            // Back out the way it came, in reverse.
            if (up)
            {
                for (t = 0; t < 60 * 40 && v.Body.Position.Z > site.Z - Run - 8f; t++)
                {
                    if (t % 20 < 20 * throttle) _game.Controls.Hold(Key.S); else _game.Controls.Hold(Key.S, false);
                    yield return 0;
                }
                bool down = v.Body.Position.Z <= site.Z - Run - 8f;
                _game.Controls.ReleaseAll();
                foreach (int x in _drive.Wait(120)) yield return x;
                Check(down && v.Structure.BlockCount == blocks && v.Body.Integrity >= hull - 0.01f,
                    $"and backs out down it {name}, whole ({t / 60f:F1} s, {v.Structure.BlockCount} of {blocks} blocks, hull {v.Body.Integrity:F0} of {hull:F0})");
            }
            _game.Survivor.StandUp();
            _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(site.X + 20f, site.Z - 10f) + Vector3.Up * 0.3f).ToNumerics());
            _game.Zone.Remove(v);
            foreach (int x in _drive.Wait(10)) yield return x;
        }
    }

    /// <summary>The height of what a craft is over: the bay's floor, its ramp's slope or the ground.</summary>
    float Under(Vessel v, Vessel bay)
    {
        N.Vector3 p = v.Body.Position, o = bay.ToWorld(N.Vector3.Zero).ToNumerics();
        float z = p.Z - o.Z + 0.5f;
        return MathF.Abs(p.X - o.X) > Half || z < -Run ? _game.Zone.Grounds.Top(p.X, p.Z) : o.Y - 0.5f + (z >= 0f ? Top : Top + z / 2f);
    }

    /// <summary>A picture from beside the ramp's foot (windowed runs with <c>--shots</c>).</summary>
    IEnumerable<int> Shoot(string name, Vector3 site)
    {
        if (DisplayServer.GetName() == "headless" || Arg("shots") is not { } dir) yield break;
        Vector3 eye = site + new Vector3(16f, 7f, -15f), mid = site + new Vector3(0f, 2f, -2f);
        _game.FixedCamera = new Transform3D(Basis.LookingAt(mid - eye, Vector3.Up), eye);
        yield return 0;
        yield return 0;
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, name + ".png");
        GD.Print(GetViewport().GetTexture().GetImage().SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
        _game.FixedCamera = null;
    }
}
