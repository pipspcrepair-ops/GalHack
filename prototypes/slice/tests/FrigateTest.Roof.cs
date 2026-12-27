using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using Godot;
using Slice.Game;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The way out onto the frigate's roof (owner, 24 Dec: "I think a passage and a door letting us out onto the roof from deck 3 would be very helpful
/// for roof top repairs or spacewalks", "A door with a window so we can see our through the door though"): --part=roof. A sleeper walks from deck 3's
/// corridor through both its doors onto the roof, round to the tower's ladder and up it, and back in, on the keys a player has, and the corridor keeps
/// its air all the way; with both doors shut the lock is a room of its own.
/// </summary>
public partial class FrigateTest
{
    /// <summary>STAGING: put flying at a place, then climbed into orbit with a sleeper in its chair, stopped, and the sleeper on their feet.</summary>
    IEnumerable<int> ToSpace(System.Numerics.Vector3 from, float heading)
    {
        _v.Controller.Place(_v.Body, from, heading);
        if (!Check(_game.Survivor.Sit(_v, Pilots), "a sleeper sits in its command chair for the climb")) yield break;
        _v.Power.ChargeMJ = _v.Power.CapacityMJ;
        foreach (int x in _drive.Wait(60)) yield return x;
        _game.Controls.Hold(Key.Space);
        for (int i = 0; i < 60 * 150 && !_game.InOrbit; i++) yield return 0;
        for (int i = 0; i < 60 * 8 && _game.InOrbit; i++) yield return 0;
        _game.Controls.ReleaseAll();
        if (!Check(_game.InOrbit, $"it climbs into orbit ({_v.Controller.ConsoleMessage})")) yield break;
        for (int i = 0; i < 60 * 60 && _v.Body.InParentVelocity.Length() > 0.05f; i++) yield return 0;
        _game.Survivor.StandUp();
    }

    /// <summary>The same walk with the ship stopped in space, where only the boots hold them to the roof (--case=space).</summary>
    IEnumerable<int> RoofInSpace()
    {
        foreach (int x in ToSpace(_v.Body.InParentPosition + System.Numerics.Vector3.UnitY * 500f, 0f)) yield return x;
        if (!_game.InOrbit) yield break;
        _v.Controller.Place(_v.Body, _v.Body.InParentPosition, 0f); // STAGING: her up the zone's, as the walk's steps are written
        foreach (int x in _drive.Wait(60)) yield return x;
        foreach (int x in Roof(" in space")) yield return x;
    }

    IEnumerable<int> Roof(string where = "")
    {
        Int3 before = new(7, 13, -21), corridor = new(7, 13, -16), inside = new(3, 13, -21), roof = new(0, 13, -21), aft = new(0, 13, -24), foot = new(1, 13, -24), top = new(4, 18, -24);
        Structure s = _v.Structure;
        _game.Survivor.PlaceAboard(_v, Feet(corridor));
        for (int i = 0; i < 600 && (Leaking().Count > 0 || i < 120); i++) yield return 0;
        Room lock_ = _v.Rooms.At(inside), hall = _v.Rooms.At(corridor);
        Check(lock_ is { Sealed: true } && hall is { Sealed: true } && lock_ != hall && _v.Rooms.At(roof) is not { Sealed: true },
            $"the roof airlock{where} is a room of its own between deck 3's corridor and the open roof, both its doors shut ({lock_?.Cells.Count} m³, sealed {lock_?.Sealed}; the corridor {hall?.Cells.Count} m³, sealed {hall?.Sealed})");

        // The corridor's air all the way: how long it stood open to the outside.
        int lost = 0, ticks = 0;
        var stops = new List<string>();
        IEnumerable<int> Walked(IEnumerable<int> steps)
        {
            foreach (int x in steps)
            {
                ticks++;
                if (_v.Rooms.At(corridor) is not { Sealed: true }) lost++;
                yield return x;
            }
        }
        IEnumerable<int> Out()
        {
            foreach (var (to, how) in new[] { (before, "to its door"), (inside, "through the inner door"), (roof, "through the outer door"), (aft, "round to the ladder") })
                foreach (int x in Step(to, how, stops)) yield return x;
            foreach (int x in Up(foot, top, stops)) yield return x;
        }
        IEnumerable<int> Back()
        {
            foreach (int x in Down(foot, top, stops)) yield return x;
            foreach (var (to, how) in new[] { (aft, "off the ladder's foot"), (roof, "back to the outer door"), (inside, "in by it"), (before, "in by the inner door"), (corridor, "along the corridor") })
                foreach (int x in Step(to, how, stops)) yield return x;
        }
        foreach (int x in Walked(Out())) yield return x;
        Check(stops.Count == 0, $"a sleeper{where} walks from deck 3's corridor out onto the roof by the airlock and up the ladder onto the tower{(stops.Count > 0 ? $"; stopped {string.Join("; ", stops)}" : "")}");
        foreach (int x in Walked(Back())) yield return x;
        Check(stops.Count == 0, $"and{where} back down it and in{(stops.Count > 0 ? $"; stopped {string.Join("; ", stops)}" : "")}");
        Check(ticks > 0 && lost == 0, $"the corridor keeps its air all the way{where}, the doors opening for them ({lost} of {ticks} ticks open to the outside)");
    }

    /// <summary>From the corridor, both doors shut, one and two steps back; from inside the lock; from the roof and from up the tower (--shots=DIR).</summary>
    IEnumerable<int> RoofViews()
    {
        _game.Visor.Visible = false;
        _game.Survivor.PlaceAboard(_v, new System.Numerics.Vector3(0f, 1.55f, -20f)); // (out of it all, the bay's floor: no door opens for them)
        for (int i = 0; i < 600 && Leaking().Count > 0; i++) yield return 0;
        foreach (var (name, x, y, z, tx, ty, tz) in new[]
        {
            ("1-near", 6.7f, 1.6f, -21f, 0f, 1.4f, -21f), ("2-back", 7.9f, 1.6f, -21f, 0f, 1.4f, -21f), ("3-along", 7.6f, 1.6f, -14f, 6f, 1.3f, -23f), ("4-lock", 4.3f, 1.6f, -21f, 0f, 1.4f, -21f),
            ("5-roof", -5f, 1.6f, -16f, 2f, 1.4f, -22f), ("6-tower", 3f, 6.6f, -24f, -6f, 1f, -20f),
        })
        {
            Vector3 eye = At(x, 12.5f + y, z), to = At(tx, 12.5f + ty, tz);
            _game.FixedCamera = new Transform3D(Basis.LookingAt(to - eye, Vector3.Up), eye);
            foreach (int w in _drive.Wait(40)) yield return w;
            Save($"roof-{name}");
        }
    }
}
