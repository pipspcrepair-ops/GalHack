using System;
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
    /// What falls among a falling wreck's blocks and touches none of them: the wreck is struck and turns, and it falls on as one well beside the wreck does, a heavy block and a lamp of a few hundred
    /// grams, which air that went with the wreck would take along.
    /// </summary>
    IEnumerable<int> Among()
    {
        Catalogue cat = Zone.Data.Catalogue;
        const int Half = 12, Tall = 5;
        const float Up = 90f, Off = 7f, Beside = 34f;
        Vector3 at = Play.FlatSpot(_game.Start, 90f, Rolled.Next(6), span: 40f), side = Vector3.Right.Rotated(Vector3.Up, Rolled.NextSingle() * Mathf.Tau);
        foreach (int x in StandAt(_game, at + side * (Beside + 30f))) yield return x;

        Structure Of(string name, IEnumerable<Int3> cells, string type)
        {
            var s = new Structure(cat) { Name = name, Mode = CoreMode.Flight };
            foreach (Int3 c in cells) s.Set(c, Building.Make(s, cat.Type(type)));
            s.DirtyChunks.Clear();
            return s;
        }
        Vessel Loose(Structure s, Vector3 where)
        {
            Vessel v = Vessel.Spawn(Zone, s, where.ToNumerics(), 0f, landed: false);
            Zone.Physics.MakeWreck(v.Body);
            return v;
        }
        var walls = from y in Enumerable.Range(0, Tall) from i in Enumerable.Range(-Half, 2 * Half) from c in new[] { new Int3(i, y, -Half), new Int3(Half, y, i), new Int3(-i, y, Half), new Int3(-Half, y, -i) } select c;
        Vector3 high = at + Vector3.Up * Up, mid = high + Vector3.Up * (Tall * 0.5f);
        Vessel ring = Loose(Of("Ring", walls, "iron-plated"), high);
        for (int i = 0; i < 60 * 20 && ring.PendingShapes > 0; i++) yield return 0;
        var starts = new List<(Vessel V, Vector3 Where)> { (ring, high) };
        var pairs = new List<(string What, Vessel In, Vessel Out)>();
        foreach (var (what, type, way) in new[] { ("a plated block", "iron-plated", side), ("a lamp", "light", -side) })
        {
            Vector3 there = mid + way * Off, beside = there + way.Cross(Vector3.Up) * Beside;
            pairs.Add((what, Loose(Of("In", new[] { new Int3(0, 0, 0) }, type), there), Loose(Of("Out", new[] { new Int3(0, 0, 0) }, type), beside)));
            starts.Add((pairs[^1].In, there));
            starts.Add((pairs[^1].Out, beside));
        }
        Vector3 Middle(Vessel v) => v.Body.WorldCenterOfMass.ToGodot();
        Vector3 Goes(Vessel v) => v.Body.WorldPointVelocity(v.Body.WorldCenterOfMass).ToGodot();
        // All from rest and from their places, on one tick: they fall side by side.
        foreach (var (v, where) in starts)
        {
            Body b = v.Body;
            Riding.Move(b, null);
            (b.InParentPosition, b.InParentRotation, b.InParentVelocity, b.InParentAngularVelocity) = (where.ToNumerics(), N.Quaternion.Identity, N.Vector3.Zero, N.Vector3.Zero);
            Zone.Physics.Placed(b);
            v.Binding.Teleport();
        }
        foreach (int x in Play.Drive.Wait(20)) yield return x;
        var before = pairs.Select(p => Goes(p.In) - Goes(p.Out)).ToList();
        float mass = ring.Body.Mass, reach = Half + 0.5f;
        Vector3 blow = Vector3.Back * (mass * 10f);
        Zone.Physics.AddImpulseAt(ring.Body, blow.ToNumerics(), (Middle(ring) + Vector3.Right * reach).ToNumerics(), ForceKind.Contact);
        Zone.Physics.AddImpulseAt(ring.Body, (-blow).ToNumerics(), (Middle(ring) - Vector3.Right * reach).ToNumerics(), ForceKind.Contact);
        Zone.Physics.AddImpulse(ring.Body, new N.Vector3(0f, mass, 0f), ForceKind.Contact);
        var apart = new float[pairs.Count];
        var its = new int[pairs.Count];
        float turned = 0f;
        int ticks = 0;
        for (; ticks < 45; ticks++)
        {
            yield return 0;
            turned = MathF.Max(turned, ring.Body.InParentAngularVelocity.Length());
            for (int i = 0; i < pairs.Count; i++)
            {
                var (_, one, twin) = pairs[i];
                if (ring.Structure.Inside.Has(ring.Body.FromWorld(one.Body.WorldCenterOfMass))) its[i]++;
                apart[i] = MathF.Max(apart[i], (Goes(one) - Goes(twin) - before[i]).Length());
            }
        }
        // (In a window, a picture of each with its twin, from over them: side by side as they should be, the one between the blocks of the wreck.)
        if (FailShots != null)
            for (int i = 0; i < pairs.Count; i++)
            {
                Vector3 one = Middle(pairs[i].In), twin = Middle(pairs[i].Out), outward = (one - Middle(ring)).Slide(Vector3.Up).Normalized(), look = (one + twin) * 0.5f, eye = look + outward * 17f + Vector3.Up * 24f;
                _game.FixedCamera = new Transform3D(Basis.LookingAt(look - eye, Vector3.Up), eye);
                foreach (int x in Play.Drive.Wait(3)) yield return x;
                Shot($"among-{pairs[i].What.Split(' ')[^1]}");
                _game.FixedCamera = null;
            }
        bool staged = turned > 0.5f && its.All(n => n > 30) && pairs.All(p => p.Out.Body.Frame == null && Zone.Vessels.Contains(p.In));
        if (!staged) Fail($"SET-UP MISS: among a wreck's blocks: it turned at {turned:F2} rad/s at the most, {string.Join(" and ", its)} of {ticks} ticks among them");
        for (int i = 0; i < pairs.Count; i++)
        {
            var (what, one, twin) = pairs[i];
            Check(staged && apart[i] < 0.5f, $"{what} falling among a falling wreck's blocks and touching none falls on as it did when that is struck and turns "
                + $"({one.Body.Mass:F1} kg, {Off:F0} m from the middle of one of {mass / 1000f:F0} t that turns at {turned:F2} rad/s: {apart[i]:F2} m/s off how one beside it falls; {its[i]} of {ticks} ticks among them)");
        }
        foreach (var (_, one, twin) in pairs) { Zone.Remove(one); Zone.Remove(twin); }
        Zone.Remove(ring);
        foreach (int x in Play.Drive.Wait(10)) yield return x;
    }
}
