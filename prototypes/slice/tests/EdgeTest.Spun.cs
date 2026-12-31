using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

public partial class EdgeTest
{
    /// <summary>
    /// A light block come off a long way from the middle of its ship, and spinning: the air it falls through is what goes past the block, never past where its ship's middle would be. It falls as one
    /// does that is its own middle.
    /// </summary>
    IEnumerable<int> Spun()
    {
        Catalogue cat = Zone.Data.Catalogue;
        const float Up = 90f, Beside = 12f;
        Vector3 at = Play.FlatSpot(_game.Start, 90f, Rolled.Next(6), span: 40f), side = Vector3.Right.Rotated(Vector3.Up, Rolled.NextSingle() * Mathf.Tau);
        foreach (int x in StandAt(_game, at + side * 40f)) yield return x;
        var told = new List<string>();
        bool all = true;
        // (The last as a block of 2 kg went round 3.5 m from its middle, where its ship's was, for a third of a second: 31 Dec.)
        foreach (var (what, type, off, turns) in new[] { ("a lamp", "light", new Int3(30, 4, -12), 12f), ("a plated block", "iron-plated", new Int3(30, 4, -12), 12f), ("a lamp", "light", new Int3(3, 0, -2), 34f) })
        {
            Vessel One(Int3 cell, Vector3 where)
            {
                var s = new Structure(cat) { Name = what, Mode = CoreMode.Flight };
                s.Set(cell, Building.Make(s, cat.Type(type)));
                s.DirtyChunks.Clear();
                Vessel v = Vessel.Spawn(Zone, s, where.ToNumerics(), 0f, landed: false);
                Zone.Physics.MakeWreck(v.Body);
                return v;
            }
            Vector3 high = at + Vector3.Up * Up;
            Vessel far = One(off, high), near = One(new Int3(0, 0, 0), high);
            for (int i = 0; i < 60 * 10 && far.PendingShapes + near.PendingShapes > 0; i++) yield return 0;
            N.Vector3 spin = new N.Vector3(0.6f, 0.64f, 0.48f) * turns;
            foreach (var (v, where) in new[] { (far, high), (near, high + side * Beside) })
            {
                Body b = v.Body;
                (b.InParentRotation, b.InParentAngularVelocity) = (N.Quaternion.Identity, spin);
                b.InParentPosition += where.ToNumerics() - b.WorldCenterOfMass;
                b.InParentVelocity = -N.Vector3.Cross(spin, b.WorldCenterOfMass - b.WorldPosition); // (its middle at rest)
                Zone.Physics.Placed(b);
                v.Binding.Teleport();
            }
            N.Vector3 Goes(Vessel v) => v.Body.WorldPointVelocity(v.Body.WorldCenterOfMass);
            float apart = 0f, spun = float.PositiveInfinity;
            for (int t = 0; t < 60; t++)
            {
                yield return 0;
                apart = Mathf.Max(apart, (Goes(far) - Goes(near)).Length());
                spun = Mathf.Min(spun, far.Body.WorldAngularVelocity.Length());
            }
            bool ok = apart < 0.5f;
            all &= ok;
            if (spun < turns * 0.5f || far.Body.Frame != null || near.Body.Frame != null) Fail($"SET-UP MISS: a spun block: it turns at {spun:F1} rad/s, held {far.Body.Frame != null} and {near.Body.Frame != null}");
            told.Add($"{what} of {far.Body.Mass:F1} kg, {(far.Body.WorldCenterOfMass - far.Body.WorldPosition).Length():F0} m from its ship's middle, {spun:F0} rad/s: {apart:F2} m/s off{(ok ? "" : " WRONG")}");
            Zone.Remove(far);
            Zone.Remove(near);
            foreach (int x in Play.Drive.Wait(5)) yield return x;
        }
        Check(all, $"a light block that comes off far from its ship's middle and spins falls as one does that is its own middle ({string.Join("; ", told)})");
    }
}
