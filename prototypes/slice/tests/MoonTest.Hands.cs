using System.Collections.Generic;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using Slice.Orbit;
using Slice.Vessels;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>Off the start world the hands, the arms and the suit work as on it (root-fix T2.5): in orbit, and on the first moon.</summary>
public partial class MoonTest
{
    /// <summary>Stopped in orbit, up out of the seat and floated clear of the Skiff (else the aim meets its cabin): a pistol and the tool on a raiders' hull, building, a wreck claimed and a raiders' chair refused; and back in.</summary>
    IEnumerable<int> HandsInOrbit()
    {
        GD.Print("-- hands in orbit --");
        Vector3 held = _skiff.Body.InParentPosition.ToGodot(); // the Skiff brought to a stop first: let go, it holds its course, and would carry on away
        foreach (int x in _pilot.FlyTo(_skiff, () => held, 40f, 30f)) yield return x;
        foreach (int x in _drive.Tap(Key.F)) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;
        if (!Check(_game.Survivor.Seated == null, "up out of the seat in orbit")) yield break;
        // Off the deck and floating, till they are well clear of all of the Skiff: what is set down beside them then has nothing of it between.
        // (Space held for a set moment left them against its cabin on some worlds, and the pistol, the tool and the core all met that.)
        float off = 0f;
        for (int i = 0; i < 600 && off < 5f; i++)
        {
            _game.Controls.Hold(Key.Space, off < 2f);
            yield return 0;
            off = Off(_skiff, _game.Survivor.WorldEye());
        }
        _game.Controls.ReleaseAll();
        if (off < 5f) Fail($"set-up: never floated clear of the Skiff in orbit ({off:F1} m off its hull)");
        foreach (int x in _pilot.Stop()) yield return x; // (drifting on, the hull set beside you would soon be out of the tool's reach)
        foreach (int x in OffWorld.OnHull(_game, _drive, "in orbit")) yield return x;
        foreach (int x in OffWorld.Builds(_game, _drive, "in orbit")) yield return x;
        foreach (int x in OffWorld.Claims(_game, _drive, "in orbit")) yield return x;
        // Floated back beside the chair (no ground to walk to it on; beside it, as a suit's thrusters only push where it looks, and
        // the look can't turn straight down onto it from over the cabin), and in.
        Vector3 Chair() => _skiff.Body.InParentPoint(_skiff.Seat.Value).ToGodot();
        Vector3 side = (_game.Survivor.WorldEye() - Chair()) with { Y = 0f };
        side = (side.LengthSquared() > 1e-4f ? side.Normalized() : Vector3.Right) * 2.5f + Vector3.Up * 0.5f;
        GD.Print($"  (floating back from {_game.Survivor.WorldEye().DistanceTo(Chair()):F1} m off the chair, {_game.Survivor.Body.WorldVelocity.Length():F1} m/s, the Skiff {_skiff.Body.InParentVelocity.Length():F1} m/s)");
        foreach (int x in _pilot.FloatTo(() => Chair() + side, 1f, 40f)) yield return x;
        foreach (int x in _pilot.Stop()) yield return x;
        foreach (int x in _pilot.Board(_skiff)) yield return x;
        Check(_game.Survivor.Seated == _skiff, "floated back into the Skiff's seat in orbit");
    }

    /// <summary>How far a point is off the box a craft's blocks fill, m: 0 in it.</summary>
    static float Off(Vessel v, Vector3 at)
    {
        var (lo, hi) = v.Structure.Bounds();
        float cell = v.Structure.Grid.CellSize;
        Vector3 its = GodotMath.WorldTransformOf(v.Body).AffineInverse() * at / cell;
        var least = new Vector3(lo.X - 0.5f, lo.Y - 0.5f, lo.Z - 0.5f);
        var most = new Vector3(hi.X + 0.5f, hi.Y + 0.5f, hi.Z + 0.5f);
        return its.DistanceTo(its.Clamp(least, most)) * cell;
    }

    /// <summary>
    /// Out on a moon's ground: the suit feels the moon's own air, a pistol and the tool work on a hull and the tool on its ground, a
    /// raider fires into the moon's own shots; it is built on, a wreck claimed and a raiders' chair refused, a bike ridden, the game's
    /// hooks reach the sleeper, and a door opens with its field on its own power.
    /// </summary>
    IEnumerable<int> HandsOnMoon(Celestial moon)
    {
        GD.Print($"-- hands on {moon.Name} --");
        string on = $"on {moon.Name}";
        OffWorld.SuitReadsHere(_game, on);
        foreach (int x in OffWorld.OnHull(_game, _drive, on)) yield return x;
        foreach (int x in OffWorld.Gathers(_game, _drive, on)) yield return x;
        var rng = Rolls.From(_game.World.Seed);
        foreach (int x in OffWorld.RaiderFires(_game, _drive, rng, _game.Survivor.WorldFeet - _skiff.Body.InParentPosition.ToGodot(), on)) yield return x;
        Vector3 stood = _game.Survivor.WorldFeet;
        foreach (int x in OffWorld.Builds(_game, _drive, on)) yield return x;
        foreach (int x in OffWorld.Claims(_game, _drive, on)) yield return x;
        foreach (int x in OffWorld.Bike(_game, _drive, on)) yield return x;
        foreach (int x in OffWorld.Reaches(_game, _drive, rng, on)) yield return x;
        foreach (int x in OffWorld.Doors(_game, _drive, on)) yield return x;
        foreach (int x in OffWorld.ViewReadsHere(_game, _drive, on)) yield return x;
        _game.Survivor.PlaceOutside(stood.ToNumerics()); // (back where they stood, the Skiff's way)
    }
}
