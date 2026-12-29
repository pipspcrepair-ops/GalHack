using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Cell = TerrainDigging.Terrain.Int3;
using N3 = System.Numerics.Vector3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

public partial class CraftLegsTest
{
    /// <summary>How deep the ground is dug away, and how far a craft may be left over what is under it, m.</summary>
    const float Deep = 3f, Clear = 0.2f;

    /// <summary>
    /// The ground dug away by somebody standing there from the start, the craft's power on and nobody flying it (--part=dug): vessels rest on whatever ground is left (DESIGN.md, "Dig anywhere"). One
    /// standing on its feet comes down onto it, whether the ground goes from under all of it or from under its feet only. One left in the air stays up there, and a hover craft goes on hovering.
    /// </summary>
    IEnumerable<int> DugAway()
    {
        Structure Of(string name) => Copy(_game.Menu.Root.Blueprints.Library.Starters.FirstOrDefault(e => e.Name == name)?.Plan ?? throw new InvalidOperationException($"SET-UP MISS: no stock {name}"));
        var hung = new List<string>();
        int dug = 0;
        float off = 55f;
        foreach (var (name, feetOnly) in new[] { ("Shuttle", false), ("Shuttle", true), ("Frigate", false), ("Frigate", true) })
        {
            Vessel v = null;
            foreach (int x in Set(TestRows.Ours(Of(name)), off, 0f, s => v = s)) yield return x;
            off += 45f;
            foreach (int x in Play.Drive.Wait(90)) yield return x;
            List<Foot> stood = Feet(v);
            if (v.Controller is not { Frozen: true } || !v.Powered || stood.Count == 0 || stood.Any(f => f.Ground is not { } g || g > f.Length + Clear)) { hung.Add($"SET-UP MISS: the {name} isn't standing on its feet under power ({Said(stood)})"); continue; }
            float from = v.Body.WorldPosition.Y;
            int cells = 0;
            foreach (int x in DigUnder(v, feetOnly, n => cells = n)) yield return x;
            for (int i = 0, still = 0; i < 600 && still < 120; i++)
            {
                yield return 0;
                still = v.Controller is { Frozen: true } ? still + 1 : 0;
            }
            foreach (int x in Snap(v, $"dug-{name}-{(feetOnly ? "feet" : "all")}", near: true, wide: true)) yield return x;
            List<Foot> feet = Feet(v);
            float belly = Belly(v), least = MathF.Min(feet.Select(f => f.Ground is { } g ? MathF.Max(0f, g - f.Length) : float.PositiveInfinity).DefaultIfEmpty(float.PositiveInfinity).Min(), belly);
            string how = $"the {name}, {cells} cells dug from under {(feetOnly ? "its feet" : "all of it")}: it came down {from - v.Body.WorldPosition.Y:F2} m and is {(v.Controller is { Frozen: true } ? "at rest" : "AWAKE")}, its feet "
                + $"{string.Join(", ", feet.Select(f => f.Ground is { } g ? $"{(g - f.Length) * 100f:F0}" : "?"))} cm short of the ground, its hull {belly:F2} m over it";
            GD.Print($"  ({how})");
            dug++;
            if (cells == 0) hung.Add($"SET-UP MISS: nothing dug: {how}");
            else if (v.Controller is not { Frozen: true } || least > Clear || belly < -0.3f) hung.Add(how);
            Zone.Remove(v);
            for (int i = 0; i < 10; i++) yield return 0;
        }
        Check(dug > 0 && hung.Count == 0, $"the ground dug away from under a craft standing on its feet, its power on, nobody flying it and somebody there, it comes to rest on what is left ({dug} dug under{string.Concat(hung.Select(h => "; not: " + h))})");

        // Left in the air: it hovers there, over a hole too.
        Vessel up = null;
        foreach (int x in Set(TestRows.Ours(Of("Shuttle")), off, 5f, s => up = s)) yield return x;
        off += 45f;
        foreach (int x in Play.Drive.Wait(180)) yield return x;
        N3 hung_ = up.Body.WorldPosition;
        bool flew = up.Controller is { Frozen: false, Settling: false } && up.Powered && Belly(up) > 2f;
        int taken = 0;
        foreach (int x in DigUnder(up, false, n => taken = n)) yield return x;
        float strayed = 0f;
        for (int i = 0; i < 480; i++)
        {
            yield return 0;
            strayed = MathF.Max(strayed, N3.Distance(up.Body.WorldPosition, hung_));
        }
        Check(flew && taken > 0 && strayed < 0.05f, $"one left in the air under power stays there when a hole is dug under it ({(flew ? "" : "SET-UP MISS: it wasn't in the air; ")}{taken} cells dug, its hull now {Belly(up):F1} m over the ground, moved {strayed * 100f:F1} cm in 8 s)");
        Zone.Remove(up);
        for (int i = 0; i < 10; i++) yield return 0;

        // A hover craft: on its plates over what is left.
        Vessel rover = null;
        foreach (int x in Set(TestRows.Ours(Of("Hover Rover")), off, 0.5f, s => rover = s)) yield return x;
        foreach (int x in Play.Drive.Wait(300)) yield return x;
        bool Hovers() => rover.Controller is { Frozen: false, Settling: false, Hover: not null } && rover.Powered && !rover.Body.OnFloor && Belly(rover) > 0.05f;
        bool rode = Hovers();
        (float Y, float Over) was = (rover.Body.WorldPosition.Y, Belly(rover));
        foreach (int x in DigUnder(rover, false, n => taken = n)) yield return x;
        foreach (int x in Play.Drive.Wait(480)) yield return x;
        foreach (int x in Snap(rover, "dug-rover", near: true, wide: true)) yield return x;
        string rides = $"{taken} cells dug; it went {was.Y - rover.Body.WorldPosition.Y:F2} m down, its hull {Belly(rover):F2} m over the ground, {was.Over:F2} before, {(rover.Controller is { Frozen: true } ? "at rest" : "awake")}, tipped {Mathf.RadToDeg(MathF.Acos(MathF.Min(1f, MathX.Up(rover.Body.WorldRotation).Y))):F0} degrees";
        GD.Print($"  (the Hover Rover: {rides})");
        Check(rode && taken > 0 && Hovers(), $"and a hover craft goes on hovering over what is left ({(rode ? "" : "SET-UP MISS: it wasn't hovering; ")}{rides})");
        Zone.Remove(rover);
        for (int i = 0; i < 10; i++) yield return 0;
    }

    /// <summary>STAGING: a craft of the sleeper's, fuelled, its power on, on flat ground of its own (landed, or so high over how it would stand), the sleeper just past its reach from it.</summary>
    IEnumerable<int> Set(Structure plan, float off, float high, Action<Vessel> set)
    {
        float reach = RoughGroundSweep.Reach(plan);
        Vector3 flat = Play.FlatSpot(_game.Start, off, 0f, 0.35f, span: 1.2f * reach); // (its own ground: a cratered world has none flat for twice that)
        foreach (int x in StandAt(_game, flat + Vector3.Right * (reach + Deep + 3f))) yield return x;
        Playthrough.Clearing(Zone, flat, reach + 8f);
        float y = new Standing(plan, new StructureVessel(plan, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap).Legs.Count > 0 ? Stood(plan, flat, 0f) : flat.Y + 1.5f;
        Vessel v = Vessel.Spawn(Zone, plan, new N3(flat.X, y + high, flat.Z), 0f, landed: high == 0f);
        Fuel(v);
        v.PowerOn = true;
        set(v);
    }

    /// <summary>STAGING: the ground taken away under a craft in the Sleeper tool's own bites, one a tick, from the top down: under its feet only, or under the whole of it and a metre and a half round it.</summary>
    IEnumerable<int> DigUnder(Vessel v, bool feetOnly, Action<int> took)
    {
        Structure s = v.Structure;
        var at = new List<Vector3>();
        void Under(N3 p)
        {
            if (!at.Any(q => new Vector2(q.X - p.X, q.Z - p.Z).Length() < 1.4f)) at.Add(new Vector3(p.X, Zone.Grounds.Natural(p.X, p.Z), p.Z));
        }
        if (feetOnly)
            foreach (GearLeg leg in new StructureVessel(s, Zone.Data.Handling).Legs) Under(v.Body.WorldPoint(leg.Hip));
        else
            foreach (Int3 c in s.Blocks().SelectMany(b => s.CellsOf(b.pos, b.block)))
                foreach (var (dx, dz) in new[] { (0f, 0f), (1.5f, 0f), (-1.5f, 0f), (0f, 1.5f), (0f, -1.5f) })
                    Under(v.Body.WorldPoint(StructureBridge.CellCenter(s, c)) + new N3(dx, 0f, dz));
        int cells = 0;
        for (float d = 0.5f; d < Deep; d += 1.2f)
            foreach (Vector3 p in at)
            {
                cells += Zone.Edits.Dig(Cell.Floor(new N3(p.X, p.Y - d, p.Z)), 2f).Removed.Count;
                yield return 0;
            }
        took(cells);
    }
}
