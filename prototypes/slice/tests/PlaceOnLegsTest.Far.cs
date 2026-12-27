using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N3 = System.Numerics.Vector3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

public partial class PlaceOnLegsTest
{
    /// <summary>
    /// A Skiff with nobody near, switched off, comes down the last metre and a half onto flat ground and onto uneven ground whose collision isn't
    /// built (that is only round the sleeper): it stands there on its legs as one flown down beside them does, and still does, unmoved, once they
    /// come back and the ground collides. The same for a Hover Rover, which has no legs: its lowest corner on the ground, and none of it in it.
    /// </summary>
    IEnumerable<int> CameDownFar(params Structure[] plans)
    {
        var hangs = new List<string>();
        var moved = new List<string>();
        int down = 0;
        foreach (var (plan, what, at, range) in plans.SelectMany(p => Sites(p).Take(3).Select(s => (p, s.What, s.At, s.Range))).ToList())
        {
            Vessel v = null;
            foreach (int x in Place(plan, at, made => v = made)) yield return x;
            if (v == null) { GD.Print($"  (came down far off, {what}: PLACE took no {plan.Name}: {_why})"); continue; }
            foreach (int x in Play.Drive.Wait(60)) yield return x;
            Stood placed = Look(v);
            Vector3 away = at + Vector3.Back * 700f;
            _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(away.X, away.Z) + Vector3.Up * 0.3f).ToNumerics());
            for (int t = 0; t < 60 * 20 && Zone.Streamer.CollidesAt(v.Body.InParentPosition.ToGodot()); t++) yield return 0;
            if (Zone.Streamer.CollidesAt(v.Body.InParentPosition.ToGodot())) throw new InvalidOperationException("SET-UP MISS: the ground still collides there, 700 m from the sleeper");
            // STAGING: a metre and a half up, switched off at its core (Creative's generators never run dry).
            v.PowerOn = false;
            v.Body.InParentPosition += N3.UnitY * 1.5f;
            v.Binding.Teleport();
            v.Controller.Wake(v.Body);
            for (int t = 0; t < 60 * 10 && !(t > 30 && v.Controller.Frozen); t++) yield return 0;
            foreach (int x in Play.Drive.Wait(30)) yield return x;
            down++;
            Stood far = Look(v);
            N3 lay = v.Body.InParentPosition;
            string which = $"{plan.Name}, {what}, {range:F1} m from its lowest to its highest";
            // (Its feet's gaps never read below nothing: a leg pushed into the ground shows by how much lower it stands than it was placed here.)
            if (!v.Controller.Frozen || Hangs(far) || far.Belly < -Sunk || MathF.Abs(far.Over - placed.Over) > Apart)
                hangs.Add($"{which}: {Said(far)}, as placed {placed.Over:F2}, landed {v.Controller.Frozen}");
            _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(at.X, at.Z + Radius(plan) + 6f) + Vector3.Up * 0.3f).ToNumerics());
            for (int t = 0; t < 60 * 30 && !Zone.Streamer.CollidesAt(v.Body.InParentPosition.ToGodot()); t++) yield return 0;
            foreach (int x in Play.Drive.Wait(120)) yield return x;
            Stood back = Look(v);
            float went = (v.Body.InParentPosition - lay).Length();
            GD.Print($"  (came down far off, {which}: {Said(far)}, as placed {placed.Over:F2}; the sleeper back, {went:F2} m from there: {Said(back)})");
            if (went > Stirs || Hangs(back) || back.Belly < -Sunk) moved.Add($"{which}: {went:F2} m, {Said(back)}");
            _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(at.X + 40f, at.Z) + Vector3.Up * 0.3f).ToNumerics());
            foreach (int x in Play.Drive.Wait(5)) yield return x;
            Zone.Remove(v);
            foreach (int x in Play.Drive.Wait(5)) yield return x;
        }
        if (down < 4) throw new InvalidOperationException($"SET-UP MISS: {down} came down far off: too few to tell");
        Check(hangs.Count == 0, $"a craft that comes down where the ground has no collision, nobody near, stands on its legs there, or on its hull if it has none ({down} came down{All(hangs)})");
        Check(moved.Count == 0, $"and so it still stands, unmoved, once its sleeper is back beside it ({down} came down{All(moved)})");
    }
}
