using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N3 = System.Numerics.Vector3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

public partial class PlaceOnLegsTest
{
    /// <summary>How far a landed craft may be shifted by a small knock or by what presses on it, m, and how fast each knock leaves it going, m/s.</summary>
    const float Holds = 0.01f, Knock = 0.1f, Shove = 4f;

    /// <summary>
    /// A Skiff landed on flat ground and on uneven ground. Ten small knocks from all round, as another craft's bump leaves them (its speed changed
    /// and the craft woken, <see cref="GalHack.Physics.PhysicsWorld"/>); a second Skiff flown down onto its deck and pressed there; and one hard
    /// shove, which still moves it.
    /// </summary>
    IEnumerable<int> LegsHold(Structure plan)
    {
        var slid = new List<string>();
        var sank = new List<string>();
        var stuck = new List<string>();
        int tried = 0, pressed = 0;
        foreach (var (what, at, range) in Sites(plan).Take(2))
        {
            Vessel v = null, other = null;
            foreach (int x in Place(plan, at, made => v = made)) yield return x;
            if (v == null) { GD.Print($"  (legs hold, {what}: PLACE took none of it: {_why})"); continue; }
            foreach (int x in Play.Drive.Wait(120)) yield return x;
            if (v.Controller is not { Frozen: true } || v.Spec?.Legs is not { Length: > 0 }) throw new InvalidOperationException($"SET-UP MISS: the {v.Name} isn't standing landed on legs");
            tried++;
            N3 put = v.Body.InParentPosition;
            float worst = 0f;
            for (int k = 0; k < 10; k++)
            {
                N3 from = v.Body.InParentPosition;
                float way = k * 2.4f;
                v.Body.InParentVelocity += new N3(MathF.Cos(way), k % 3 == 0 ? -1f : 0f, MathF.Sin(way)) * Knock;
                v.Controller.Wake(v.Body);
                for (int i = 0; i < 90; i++)
                {
                    yield return 0;
                    worst = MathF.Max(worst, (v.Body.InParentPosition - from).Length());
                }
            }
            GD.Print($"  (legs hold, {what}, {range:F1} m from its lowest to its highest: ten knocks of {Knock} m/s move it {worst * 1000f:F1} mm at the most, {(v.Body.InParentPosition - put).Length() * 1000f:F1} mm in all; landed again {v.Controller.Frozen})");
            if (worst > Holds || !v.Controller.Frozen) slid.Add($"{what}: {worst * 1000f:F0} mm, landed again {v.Controller.Frozen}");

            // Another of them let down onto its deck and pressed there, its pilot holding "down".
            foreach (var (_, near, _) in Sites(plan).Take(6))
            {
                foreach (int x in Place(plan, near, made => other = made)) yield return x;
                if (other != null) break;
            }
            if (other == null) throw new InvalidOperationException($"SET-UP MISS: no second craft to press with: {_why}");
            other.Power.ChargeMJ = other.Power.CapacityMJ;
            if (!_game.Survivor.Sit(other)) throw new InvalidOperationException("SET-UP MISS: no sitting in the second craft");
            var (lo, hi) = plan.Bounds();
            float tall = (hi.Y - lo.Y + 1) * plan.Grid.CellSize;
            other.Controller.Place(other.Body, v.Body.InParentPosition + N3.UnitY * (tall + 4f), 0f); // STAGING: over it, as if flown there
            _game.Controls.Hold(Key.Space);
            foreach (int x in Play.Drive.Wait(3)) yield return x;
            _game.Controls.ReleaseAll();
            N3 before = v.Body.InParentPosition;
            float deepest = 0f, aside = 0f;
            int on = 0;
            _game.Controls.Hold(Key.Ctrl);
            for (int i = 0; i < 60 * 8; i++)
            {
                yield return 0;
                if (other.Body.Underfoot == v.Body || other.Controller.Gear?.StandingOn == v.Body) on++;
                N3 off = v.Body.InParentPosition - before;
                (deepest, aside) = (MathF.Max(deepest, -off.Y), MathF.Max(aside, new Vector2(off.X, off.Z).Length()));
            }
            _game.Controls.ReleaseAll();
            GD.Print($"  (pressed on by a second craft for {on / 60f:F1} s: {deepest * 1000f:F1} mm down, {aside * 1000f:F1} mm aside)");
            if (on < 120) throw new InvalidOperationException($"SET-UP MISS: the second craft was on its deck for {on} ticks only");
            pressed++;
            if (deepest > Holds || aside > Holds) sank.Add($"{what}: {deepest * 1000f:F0} mm down, {aside * 1000f:F0} mm aside");
            _game.Survivor.StandUp();
            _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(at.X + 40f, at.Z) + Vector3.Up * 0.3f).ToNumerics());
            foreach (int x in Play.Drive.Wait(5)) yield return x;
            Zone.Remove(other);
            foreach (int x in Play.Drive.Wait(60)) yield return x;

            N3 stood = v.Body.InParentPosition;
            v.Body.InParentVelocity += new N3(Shove, 0f, 0f);
            v.Controller.Wake(v.Body);
            foreach (int x in Play.Drive.Wait(120)) yield return x;
            float went = (v.Body.InParentPosition - stood).Length();
            GD.Print($"  (shoved at {Shove} m/s it goes {went:F2} m, and rests again {v.Controller.Frozen})");
            if (went < 0.2f || !v.Controller.Frozen) stuck.Add($"{what}: {went:F2} m, at rest again {v.Controller.Frozen}");
            Zone.Remove(v);
            foreach (int x in Play.Drive.Wait(5)) yield return x;
        }
        if (tried < 2 || pressed < 2) throw new InvalidOperationException($"SET-UP MISS: {tried} landed craft knocked, {pressed} pressed on: too few to tell");
        Check(slid.Count == 0, $"small knocks don't slide a landed craft: its legs hold it within {Holds * 100f:F0} cm ({tried} knocked{All(slid)})");
        Check(sank.Count == 0, $"nor does another craft pressing on its deck push it down through its legs or aside ({pressed} pressed on{All(sank)})");
        Check(stuck.Count == 0, $"and a hard shove still moves it, and it comes to rest again ({tried} shoved{All(stuck)})");
    }
}
