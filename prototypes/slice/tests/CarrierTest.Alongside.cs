using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using ShipHandling.Handling;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

public partial class CarrierTest
{
    /// <summary>Two carriers flying side by side, a craft parked in each that stands out of its mouth: the one closes on the other till those meet, and what holds them changes nothing of it.</summary>
    IEnumerable<int> Alongside()
    {
        GD.Print("-- two carriers alongside --");
        Structure scout = TestRows.Scout(Play.Game, Units.StandardGravity);
        var (min, max) = scout.Bounds();
        float along = max.Z - min.Z + 1;
        const float Out = 3f, Apart = 5f, Closing = 1.2f;
        _room = Round(scout, 2, 2, 5) with { Long = (int)(along * 0.5f) };
        float mouth = _room.Long + 0.5f, into = mouth + Out - along * 0.5f; // (how far from the middle of its floor each stands, its end that far out)
        N.Vector3 cruise = new(18f, 0f, 0f);
        Vessel a = Set(Bay("Tender", _room, through: true, legs: false, 0), _site + Vector3.Up * 60f, landed: false);
        Vessel b = Set(Bay("Other tender", _room, through: true, legs: false, 0), _site + Vector3.Up * 60f + Vector3.Forward * (2f * (mouth + Out) + Apart), landed: false);
        Vessel mine = Vessel.Spawn(Zone, scout, (_site + new Vector3(60f, 120f, 0f)).ToNumerics(), 0f, landed: true), other = Vessel.Spawn(Zone, scout, (_site + new Vector3(90f, 120f, 0f)).ToNumerics(), 0f, landed: true);
        _carrier = a;
        PutIn(mine, a, 0f, -into);
        PutIn(other, b, 0f, into);
        void Fly(Vessel v, N.Vector3 world)
        {
            float top = v.Stats.TopAt(new FlightConditions(Gravity, Zone.Physics.Zone.InAtmosphere(v.Body.WorldPosition)));
            v.Flight.Input = PilotInput.Hands((MathX.Unrotate(v.Body.WorldRotation, world) / MathF.Max(top, 1f)).ToGodot());
        }
        foreach (int x in Watch(0.5f)) yield return x; // (their flight models have run by then)
        // Up to speed first, the two together.
        foreach (int x in Watch(5f, () => { Fly(a, cruise); Fly(b, cruise); })) yield return x;
        int tick = 0;
        N.Vector3 stood = mine.Body.InParentPosition, stands = other.Body.InParentPosition;
        float Between() => N.Vector3.Distance(a.Body.WorldPosition, b.Body.WorldPosition) - 2f * (mouth + Out); // (from the one's end to the other's)
        bool staged = mine.Body.Frame == a.Body && other.Body.Frame == b.Body && Between() > 2f;
        if (!staged) Fail($"SET-UP MISS: two carriers alongside, a craft in each: held by {mine.Body.Frame?.Label ?? "the world"} and {other.Body.Frame?.Label ?? "the world"}, their ends {Between():F1} m apart");
        float least = Between(), began = least, fast = 0f, most = 0f;
        foreach (int x in Watch(9f, () => { Fly(a, cruise + new N.Vector3(0f, 0f, -Closing)); Fly(b, cruise); }))
        {
            yield return x;
            most = MathF.Max(most, Overlap.Deep(mine, other));
            least = MathF.Min(least, Between());
            float now = Overlap.Deep(mine, other);
            if (tick++ % 20 == 0 && Between() < 0.6f || now > 0.05f)
            {
                N.Vector3 off = b.Body.WorldPosition - a.Body.WorldPosition;
                GD.Print($"    TRACE {tick}: {now * 100f:F1} cm in, {Between():F3} apart, a off b {off.X:F3} {off.Y:F2} {off.Z:F3}, a goes {a.Body.WorldVelocity:F2}, b {b.Body.WorldVelocity:F2}; mine at {mine.Body.InParentPosition - stood:F3} goes {mine.Body.InParentVelocity:F2} asleep {mine.Body.Asleep}; other at {other.Body.InParentPosition - stands:F3} goes {other.Body.InParentVelocity:F2} asleep {other.Body.Asleep}");
            }
            fast = MathF.Max(fast, a.Body.WorldVelocity.Length());
        }
        float slid = MathF.Max(N.Vector3.Distance(mine.Body.InParentPosition, stood), N.Vector3.Distance(other.Body.InParentPosition, stands));
        Check(staged && most < 0.05f && least < 0.3f && mine.Body.Frame == a.Body && other.Body.Frame == b.Body,
            $"two carriers fly side by side at {fast:F0} m/s, a craft standing out of each, and one closes on the other: the craft come up against each other and never into each other (from {began:F1} m apart to {least:F2}; "
            + $"the one {most * 100f:F1} cm in the other at the most; they moved {slid * 100f:F1} cm where they stand)");
        foreach (Vessel v in new[] { mine, other, a, b }) Zone.Remove(v);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
    }
}
