using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using PhysicsSandbox.Bridges;
using Godot;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

public partial class EdgeTest
{
    /// <summary>
    /// A ship of two thousand shapes lying in a wood, set to fly and flown off at once, before all it stands in has been looked for (a few ticks' work): nothing it stood in holds it, turns
    /// it or harms it, and a second later it is where it is with no tree there.
    /// </summary>
    IEnumerable<int> OffInAWood()
    {
        SurfaceZone zone = Zone;
        List<Grove.Kind> kinds = Tall();
        if (kinds.Count == 0) yield break; // (told already)
        // The Frigate, and level with her belly a field of light blocks and half blocks by turns, so that no two are one shape.
        const int Field = 20;
        Catalogue cat = zone.Data.Catalogue;
        Structure Ship()
        {
            Structure s = TestRows.Ours(_game.Menu.Root.Blueprints.Library.Starters.First(e => e.Name == "Frigate").Plan);
            var (min, max) = s.Bounds();
            for (int x = -Field; x < Field; x++)
                for (int z = -Field; z < Field; z++)
                {
                    var c = new Int3((min.X + max.X) / 2 + x, min.Y, (min.Z + max.Z) / 2 + z);
                    if (!s.Has(c)) s.Set(c, Building.Make(s, cat.Type("base-block"), cat.Shape((x + z & 1) == 0 ? "cube" : "half")));
                }
            s.DirtyChunks.Clear();
            return s;
        }
        Structure plan = Ship();
        var (lo, hi) = plan.Bounds();
        float cell = plan.Grid.CellSize, half = (hi.X - lo.X + 1) * cell * 0.5f, length = (hi.Z - lo.Z + 1) * cell;
        (Vector3 from, Vector3 way) = Grove.Strip(_game, length + 16f, half + 8f);
        Vector3 across = way.Cross(Vector3.Up), middle = from + way * (length * 0.5f + 8f);
        List<Grove.Stood> trees = Grove.Wood(_game, from, way, 8f, length, half, 5f, kinds.Take(3).ToList());
        foreach (int x in StandAt(_game, middle)) yield return x;
        bool stood = false;
        foreach (int x in Grove.Wait(_game, trees, 3f, () => { }, r => stood = r)) yield return x;
        foreach (var (s, off) in zone.Streamer.SolidsNear(middle, length, canopies: true).ToList()) // (all but those planted)
            if (trees.All(t => t.Id != s.Id)) zone.Fell(s.Id, s.Center + off);
        Vector3 beside = zone.Grounds.NaturalAt(middle.X + across.X * (half + 6f), middle.Z + across.Z * (half + 6f)) + Vector3.Up * 0.2f;

        float heading = MathF.Atan2(-way.X, -way.Z);
        var turned = new Basis(Vector3.Up, heading);
        Vector3 at = middle - turned * (new Vector3(lo.X + hi.X, 0f, lo.Z + hi.Z) * 0.5f * cell);
        at.Y = plan.Cells().Max(c => { Vector3 p = turned * StructureBridge.CellCenter(plan, c.Item1).ToGodot(); return zone.Grounds.Top(at.X + p.X, at.Z + p.Z) - p.Y; }) + cell * 0.5f + 0.3f; // (clear of the ground all over)
        int knocks = 0;
        var by = new List<string>();
        Vessel up = null;
        void Met(GalHack.Physics.ImpactInfo i)
        {
            if (i.Body != up?.Body) return;
            knocks++;
            by.Add($"{i.Surface} {i.Other?.Label} {i.Point.Y - up.Body.WorldPosition.Y:F1} m over its middle");
        }
        zone.Physics.Impact += Met;
        var flights = new List<(int In, int Left, int Felled, int Shapes, N.Vector3 Rose, N.Quaternion Turn, int Knocks, string By, float Hurt, bool Sat)>();
        bool free = _game.FreePower;
        _game.FreePower = true;
        for (int k = 0; k < 2; k++) // in the wood, and again with it gone
        {
            _game.Survivor.PlaceOutside(beside.ToNumerics());
            up = Vessel.SpawnBase(zone, Ship(), at.ToNumerics(), heading);
            for (int i = 0; i < 60 * 30 && up.PendingShapes > 0; i++) yield return 0;
            bool sat = _game.Survivor.Sit(up);
            foreach (int x in Play.Drive.Wait(60)) yield return x;
            Transform3D stands = GodotMath.WorldTransformOf(up.Body);
            var met = up.HullShapes.All.SelectMany(s => WorldQuery.Of(zone).Overlaps(s.Shape, stands * s.Transform, Mask.Trees, 32)).Select(h => ((Rid)h["rid"], (int)h["shape"])).ToHashSet()
                .Select(h => zone.TreeAt(h, out GalHack.Physics.FloraTree tree) ? tree.Id : 0).ToHashSet();
            var inIt = trees.Where(t => met.Contains(t.Id)).ToList();
            foreach (Grove.Stood t in trees.Where(t => !inIt.Contains(t) && !zone.Planet.Felled.Contains(t.Id)).ToList()) zone.Fell(t.Id, t.Root); // (only their crowns are over it: it would meet those as it rises)
            foreach (int x in Play.Drive.Wait(5)) yield return x;
            up.Power.ChargeMJ = up.Power.CapacityMJ;
            up.SwitchMode(CoreMode.Flight);
            yield return 0; // (it lies there a tick, and its pilot is off)
            int left = inIt.Count(t => !zone.Planet.Felled.Contains(t.Id));
            (N.Vector3 was, N.Quaternion level, float whole) = (up.Body.WorldPosition, up.Body.WorldRotation, up.Body.Damage);
            knocks = 0;
            by.Clear();
            _game.Controls.Hold(Key.Space);
            foreach (int x in Play.Drive.Wait(60)) yield return x;
            flights.Add((inIt.Count, left, inIt.Count(t => zone.Planet.Felled.Contains(t.Id)), up.HullShapes.ShapeCount, up.Body.WorldPosition - was,
                N.Quaternion.Normalize(up.Body.WorldRotation * N.Quaternion.Inverse(level)), knocks, string.Join("; ", by.Distinct().Take(4)), up.Body.Damage - whole, sat));
            _game.Controls.Hold(Key.Space, false);
            _game.Survivor.StandUp();
            _game.Survivor.PlaceOutside(beside.ToNumerics());
            zone.Remove(up);
            foreach (int x in Play.Drive.Wait(30)) yield return x;
        }
        _game.FreePower = free;
        zone.Physics.Impact -= Met;
        var (wood, open) = (flights[0], flights[1]);
        if (!stood || wood.In < 5 || !wood.Sat || !open.Sat || open.Rose.Y < 0.5f)
        {
            Fail($"set-up: a ship lying in a wood and flown off (they stand {stood}, it is in {wood.In} of {trees.Count}, its pilot sat {wood.Sat} and {open.Sat}, with none there it rose {open.Rose.Y:F1} m)");
            yield break;
        }
        static float Degrees(N.Quaternion q) => 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(q.W))) * 180f / MathF.PI;
        float apart = (wood.Rose - open.Rose).Length(), tilt = Degrees(N.Quaternion.Normalize(wood.Turn * N.Quaternion.Inverse(open.Turn)));
        Check(wood.Felled == wood.In && wood.Knocks <= open.Knocks && wood.Hurt == 0f && apart < 0.3f && tilt < 0.5f,
            $"a ship lying in a wood and flown off at once is let go by every tree it lay in ({wood.In} of {trees.Count}, {wood.Left} of them standing still as its pilot pulls away, {wood.Felled} felled; {wood.Shapes} shapes): a second later it is {wood.Rose.Y:F2} m up, {apart:F2} m and {tilt:F2} degrees from where it is with no tree there, {wood.Knocks} knocks{(wood.Knocks > 0 ? $" ({wood.By})" : "")} against {open.Knocks}{(open.Knocks > 0 ? $" ({open.By})" : "")}, {wood.Hurt * 100f:F1}% harm");
    }
}
