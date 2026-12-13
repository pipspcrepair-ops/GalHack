using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using Wildlife;
using S = GalHack.Structures;

namespace Slice.Tests;

/// <summary>
/// --view=sleeperbody (T7.2, one body for the sleeper): the sleeper's figure, its corpse and the Husk it becomes, side by side
/// from 3.5 m (helmet on, then off); seated in the command chair from its own eyes, from behind a quarter round and from the side; its paperdoll; and
/// a second sleeper 4 m off, seen from each one's eyes. --dir=DIR is the folder; --out the last shot.
/// </summary>
public sealed partial class Staging
{
    IEnumerable<int> SleeperBodyView()
    {
        string dirOut = _args.GetValueOrDefault("dir", "user://sleeperbody");
        Directory.CreateDirectory(dirOut);
        Harness.TimeOfDay(_game.Zone, Num("time", 0.4));
        Survivor s = _game.Survivor;
        Vector3 here = Play.FlatSpot(s.WorldFeet, 25f, span: 16f);
        s.PlaceOutside((here + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        _game.Zone.Wildlife.Frozen = true;

        // The lineup: the corpse 1.2 m to its left, the Husk 1.2 m to its right, from 3.5 m in front.
        Node3D fig = _game.Figure;
        Vector3 feet = fig.GlobalPosition, ahead = fig.GlobalBasis.Z with { Y = 0f }, side = fig.GlobalBasis.X with { Y = 0f };
        ahead = ahead.Normalized();
        side = side.Normalized();
        WildlifePatch w = _game.Zone.Wildlife;
        Creature Put(Species sp, Vector3 at)
        {
            at.Y = _game.Zone.Grounds.Natural(at.X, at.Z);
            return w.Sim.Spawn(sp, w.PatchLocal(at));
        }
        Creature dead = Put(CharacterModel.Corpse(true), feet - side * 1.2f);
        w.Sim.Kill(dead, null);
        Creature husk = Put(Husks.Turn(CharacterModel.Corpse(true), 7, DataFiles.LoadWildlife().Husks), feet + side * 1.2f);
        GD.Print($"lineup: corpse {dead.Position}, husk {husk.Position} (dead {husk.Dead}), figure {w.PatchLocal(feet)}");
        var gear = _game.Suit.Sim.Player.Gear;
        foreach (bool helmet in new[] { true, false })
        {
            gear.HelmetOn = helmet;
            s.PlaceOutside((feet + Vector3.Up * 0.2f).ToNumerics()); // (the walker had wandered off its spot by 30 m in one run)
            foreach (int x in _drive.UntilSettled()) yield return x;
            foreach (int x in _drive.Wait(30)) yield return x;
            GD.Print($"lineup: the figure {fig.GlobalPosition.DistanceTo(feet):0.00} m from its spot");
            Vector3 mid = feet + Vector3.Up * 0.9f, cam = mid + ahead * 3.5f + Vector3.Up * 0.3f;
            foreach (int x in _drive.LookAt(cam, 20)) yield return x; // (it faces the camera)
            _game.FixedCamera = new Transform3D(Basis.Identity, cam).LookingAt(mid, Vector3.Up);
            foreach (int x in _drive.Wait(3)) yield return x;
            foreach (int x in Shot(Path.Combine(dirOut, helmet ? "lineup-helmet.png" : "lineup-bare.png"))) yield return x;
        }
        _game.FixedCamera = null;
        gear.HelmetOn = true;

        // Its paperdoll.
        foreach (int x in Play.OpenMenu(Ui.MenuTab.You)) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;
        foreach (int x in Shot(Path.Combine(dirOut, "paperdoll.png"))) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;

        // Seated in the command chair: its own eyes looking down, then the chase view.
        S.BlockType chair = _game.Zone.Data.Catalogue.Type("command-chair");
        Vector3 site = here + side * 20f;
        Vessel v = SeatedTest.Floor(_game, chair, site, 0);
        foreach (int x in _drive.Wait(20)) yield return x;
        v.TakeChair(SeatedTest.Anchor);
        s.Sit(v);
        foreach (int x in _drive.Wait(2)) yield return x;
        _game.ThirdPerson = false;
        float pitch = s.Pitch;
        s.Pitch = -0.9f;
        foreach (int x in _drive.Wait(40)) yield return x;
        foreach (int x in Shot(Path.Combine(dirOut, "first-person-seated.png"))) yield return x;
        s.Pitch = pitch;
        // From outside, 2.5 m off its back quarter (as the chase view sees it, nearer).
        Vector3 hips = fig.GlobalPosition + Vector3.Up * 0.6f, front = v.ChairBasis.Z;
        _game.FixedCamera = new Transform3D(Basis.Identity, hips + (front + v.ChairBasis.X * 0.6f).Normalized() * 2.5f + Vector3.Up * 0.6f).LookingAt(hips, Vector3.Up);
        foreach (int x in _drive.Wait(3)) yield return x;
        foreach (int x in Shot(Path.Combine(dirOut, "third-person-seated.png"))) yield return x;
        // And square from its side, at the armrest's height: the forearm on it.
        _game.FixedCamera = new Transform3D(Basis.Identity, hips + v.ChairBasis.X * 1.8f + Vector3.Up * 0.1f).LookingAt(hips + Vector3.Up * 0.1f, Vector3.Up);
        foreach (int x in _drive.Wait(3)) yield return x;
        foreach (int x in Shot(Path.Combine(dirOut, "side-seated.png"))) yield return x;
        _game.FixedCamera = null;
        s.StandUp();
        foreach (int x in _drive.Wait(20)) yield return x;

        // A second sleeper 4 m ahead: each seen from the other's eyes.
        s.PlaceOutside((here + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        Sleeper b = null;
        foreach (int x in _drive.Harness.AddSleeper(_drive.Harness.Here(), here + ahead * 4f, made => b = made)) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;
        Vector3 eyeA = s.Eye().Origin, eyeB = b.Body.Eye().Origin;
        // A's own eyes are the game's first-person view (its own body and head left out, as it plays).
        foreach (int x in _drive.LookAt(eyeB - Vector3.Up * 0.6f, 20)) yield return x;
        foreach (int x in Shot(Path.Combine(dirOut, "a-sees-b.png"))) yield return x;
        // B's, from just ahead of its face (its own machine leaves its own head and body out, as A's does).
        Vector3 toA = (eyeA - eyeB).Normalized();
        _game.FixedCamera = new Transform3D(Basis.Identity, eyeB + toA * 0.45f).LookingAt(eyeA - Vector3.Up * 0.6f, Vector3.Up);
        foreach (int x in _drive.Wait(3)) yield return x;
        foreach (int x in Shot(Path.Combine(dirOut, "b-sees-a.png"))) yield return x;
        _game.FixedCamera = null;
    }
}
