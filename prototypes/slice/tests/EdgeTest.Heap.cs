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
    /// A heap of three: a beam let down across a lump that lies on a slab, further over one side than the other. It is the lump's, and the lump the slab's, and as it tips over the lump's edge its end
    /// comes down on the ground, which stops it there as if nothing held it. (Each has studs or a layer of them: a big piece, with a body made beforehand in each space it comes to, HullCopies.Few.)
    /// </summary>
    IEnumerable<int> Heap()
    {
        Catalogue cat = Zone.Data.Catalogue;
        const int Half = 8, Over = 4;
        Vector3 at = Play.FlatSpot(_game.Start, 90f, Rolled.Next(6), span: 30f);
        foreach (int x in StandAt(_game, at + Vector3.Forward * 24f)) yield return x;
        Playthrough.Clearing(Zone, at, 18f);
        Vessel One(string name, IEnumerable<Int3> cells, float over)
        {
            var s = new Structure(cat) { Name = name, Mode = CoreMode.Flight };
            foreach (Int3 c in cells) s.Set(c, Building.Make(s, cat.Type("iron-plated")));
            s.DirtyChunks.Clear();
            Vessel v = Vessel.Spawn(Zone, s, (at + Vector3.Up * (over + 0.5f)).ToNumerics(), 0f, landed: false);
            Zone.Physics.MakeWreck(v.Body);
            return v;
        }
        IEnumerable<Int3> Box(int x0, int x1, int y0, int y1, int z0, int z1) => from x in Enumerable.Range(x0, x1 - x0 + 1) from y in Enumerable.Range(y0, y1 - y0 + 1) from z in Enumerable.Range(z0, z1 - z0 + 1) select new Int3(x, y, z);
        IEnumerable<Int3> Studs(IEnumerable<Int3> of) => of.Where(c => ((c.X + c.Z) & 1) == 0);
        IEnumerable<int> Lie(Vessel v)
        {
            bool fell = false; // (it hangs where it was put till it has its shapes and its ground)
            for (int t = 0, still = 0; t < 60 * 10 && still < 40; t++)
            {
                yield return 0;
                float goes = v.Body.WorldPointVelocity(v.Body.WorldCenterOfMass).Length();
                fell |= goes > 0.3f;
                still = fell && goes < 0.05f ? still + 1 : 0;
            }
        }
        Vessel slab = One("Slab", Box(-4, 4, 0, 1, -4, 4), 0.2f);
        foreach (int x in Lie(slab)) yield return x;
        Vessel lump = One("Lump", Box(-3, 3, 0, 0, -3, 3).Concat(Studs(Box(-3, 3, 1, 1, -3, 3))).Concat(Box(-3, 3, 2, 2, -3, 3)), 2.2f);
        foreach (int x in Lie(lump)) yield return x;
        bool heap = lump.Body.Frame == slab.Body;
        Vessel beam = One("Beam", Box(Over - Half, Over + Half, 0, 0, -1, 1).Concat(Studs(Box(Over - Half, Over + Half, 1, 1, -1, 1))), 5.2f);
        float Into() => beam.ShapeCorners().Max(c => Zone.Grounds.Top(c.X, c.Z, at.Y + 30f) - c.Y);
        float deep = float.NegativeInfinity;
        int two = 0;
        for (int t = 0; t < 60 * 6; t++)
        {
            yield return 0;
            float now = Into();
            deep = Mathf.Max(deep, now);
            if (now > -0.3f && beam.Body.Frame == lump.Body && lump.Body.Frame == slab.Body) two++;
        }
        float lies = Into();
        if (two < 3) Fail($"SET-UP MISS: a beam across a lump on a slab: {two} ticks near the ground as the lump's, and that the slab's (the lump {(heap ? "was" : "wasn't")} before, and {(lump.Body.Frame == slab.Body ? "is" : "isn't")} now; its end {-lies:F2} m over the ground)");
        Check(two >= 3 && deep < 0.3f && MathF.Abs(lies) < 0.1f, $"a beam that tips over a lump lying on a slab comes down on the ground with its end, held two deep or not ({deep:F2} m into it at the deepest, {lies:F2} as it lies, {two} ticks near it as the lump's)");
        foreach (Vessel v in new[] { beam, lump, slab }) Zone.Remove(v);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
    }
}
