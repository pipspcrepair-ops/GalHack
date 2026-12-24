using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using Int3 = GalHack.Structures.Int3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// --part=doors: how the ground lies before the doors of every shipped base with one that leads outside, where PLACE sets it down (--spots=N a plan and world, 40 by default). From the ground's heights
/// alone: nobody walks, nothing is built. Of the doors with ground at their foot or over it: how many are left with so much of it that somebody has to crouch under the lintel, and how many open
/// against a hill the way out never gets up; with the base as it is set down, a metre the other way from half way, and at the better of the two.
/// </summary>
public partial class RoughGroundSweep
{
    /// <summary>What a set of doors comes to: with ground at or over the foot, to be crouched through, against a hill, with a floor dug too far under the foot to step back up.</summary>
    sealed class DoorCount
    {
        public int Doors, Over, Crouch, Steep, Under;
        public void Add(DoorCount c) => (Doors, Over, Crouch, Steep, Under) = (Doors + c.Doors, Over + c.Over, Crouch + c.Crouch, Steep + c.Steep, Under + c.Under);
        static string Share(int n, int of) => of == 0 ? "none" : $"{n} ({100f * n / of:F1}%)";
        public override string ToString() => $"{Over} of {Doors} doors with ground at or over the foot: crouch {Share(Crouch, Over)}, against a hill {Share(Steep, Over)}, a floor over 0.6 m under the foot {Share(Under, Over)}";
    }

    /// <summary>A plan's figures: as built, the other metre, the better of the two; and how many bases stood on ground level enough to sit on the lowest of it.</summary>
    sealed class PlanDoors
    {
        public readonly DoorCount Built = new(), Other = new(), Better = new(), Level = new();
        public int Spots, LevelSpots, Turned;
        public readonly List<float> Falls = new();
        public readonly SortedDictionary<string, int> None = new();
    }

    readonly SortedDictionary<string, PlanDoors> _doors = new();
    readonly SortedDictionary<string, PlanDoors> _doorKinds = new();

    IEnumerable<int> Doors(Game.Game game, WorldChoice world)
    {
        SurfaceZone z = game.Zone;
        int spots = Arg("spots") is { } n ? int.Parse(n) : 40;
        var plans = game.Menu.Root.Blueprints.Library.Starters.Where(e => e.Plan is { Mode: CoreMode.Base }).Select(e => (e.Plan, Ways: WayOut.Of(e.Plan).ToList())).Where(p => p.Ways.Count > 0).ToList();
        if (plans.Count == 0) yield break;
        for (int i = 0, tries = 0; i < spots && tries < spots * 6; tries++)
        {
            float a = Rolled.NextSingle() * MathF.Tau, d = 60f + Rolled.NextSingle() * 1500f;
            Vector3 stand = z.Grounds.NaturalAt(game.Start.X + MathF.Cos(a) * d, game.Start.Z + MathF.Sin(a) * d);
            if (z.Water != null && z.Water.LiquidAt(stand.X, stand.Z, out _)) continue;
            i++;
            game.Survivor.PlaceOutside((stand + Vector3.Up * 0.2f).ToNumerics());
            game.Survivor.Yaw = Rolled.NextSingle() * MathF.Tau;
            yield return 0;
            foreach (var (plan, ways) in plans)
            {
                float cell = plan.Grid.CellSize, feet = StructureBridge.ShapeOf(plan).FeetBelowOrigin;
                var asked = new List<(float Low, float Top, float Foot)>();
                game.Builder.BaseFoot = (low, top) =>
                {
                    float foot = Construction.BuildTool.FootOf(low, top, cell);
                    asked.Add((low, top, foot));
                    return foot;
                };
                bool found = game.Builder.FindSite(plan, out Transform3D frame, out string why);
                game.Builder.BaseFoot = null;
                int at = asked.FindLastIndex(f => MathF.Abs(f.Foot + feet - frame.Origin.Y) < 0.001f);
                if (!found || at < 0)
                {
                    foreach (PlanDoors p in new[] { Of(_doors, plan.Name), Of(_doorKinds, world.Kind) }) p.None[why ?? "?"] = p.None.GetValueOrDefault(why ?? "?") + 1;
                    continue;
                }
                var (lowest, highest, built) = asked[at];
                float half = (lowest + highest - cell) * 0.5f, other = half <= lowest ? built : built > half ? built - 1f : built + 1f;
                if (other < lowest) other = built;
                DoorCount as1 = Count(z, ways, frame, 0f), as2 = other == built ? as1 : Count(z, ways, frame, other - built);
                foreach (PlanDoors p in new[] { Of(_doors, plan.Name), Of(_doorKinds, world.Kind) })
                {
                    p.Spots++;
                    p.Falls.Add(highest - lowest);
                    p.Built.Add(as1);
                    p.Other.Add(as2);
                    p.Better.Add(as2.Crouch < as1.Crouch ? as2 : as1);
                    if (as2.Crouch < as1.Crouch) p.Turned++;
                    if (half > lowest) continue;
                    p.LevelSpots++;
                    p.Level.Add(as1);
                }
            }
        }
    }

    static PlanDoors Of(SortedDictionary<string, PlanDoors> all, string name) => all.TryGetValue(name, out PlanDoors p) ? p : all[name] = new();

    /// <summary>A base's doors with its foot so much higher than where it was set down.</summary>
    static DoorCount Count(SurfaceZone z, List<WayOut> ways, Transform3D frame, float up)
    {
        var n = new DoorCount();
        foreach (WayOut w in ways)
        {
            n.Doors++;
            float cell = w.Cell;
            Vector3 way = new(w.Way.X, 0f, w.Way.Z), across = new(w.Across.X, 0f, w.Across.Z);
            Vector3 On(Int3 c) => frame * (new Vector3(c.X, c.Y, c.Z) * cell) + Vector3.Up * up;
            float Ground(Int3 c) => On(c) is var p ? z.Grounds.Natural(p.X, p.Z) : 0f;
            float sill = On(w.First).Y - cell * 0.5f;
            // What anybody's head is under the lintel over: the best of the ways through, as wide as they are, with its highest ground from the door's face to their own half width out of it.
            float half = w.Wide * cell * 0.5f, body = Player.Survivor.Radius, over = float.MaxValue;
            Vector3 face = frame * ((new Vector3(w.First.X, w.First.Y, w.First.Z) + across * ((w.Wide - 1) * 0.5f) + way * 0.5f) * cell);
            for (float s = -(half - body); s <= half - body + 0.01f; s += 0.25f)
                over = MathF.Min(over, new[] { 0f, body * 0.5f, body }.Max(o => (face + frame.Basis * (way * o + across * s)) is var p ? z.Grounds.Natural(p.X, p.Z) : 0f) - sill);
            if (over < 0f) continue;
            n.Over++;
            List<float> floors = w.Floors(sill, Ground, out bool steep);
            if (steep) n.Steep++;
            if (floors != null) over = floors[0] - sill;
            if (over > (w.High - w.Foot + 1) * cell - Player.Survivor.Height + 0.001f) n.Crouch++;
            if (over < -0.6f) n.Under++;
        }
        return n;
    }

    void ToldDoors()
    {
        foreach (var (name, p) in _doors.Concat(_doorKinds))
        {
            if (p.None.Count > 0) GD.Print($"sweep | doors | {name}: no spot at {Kinds(p.None)}");
            if (p.Spots == 0) continue;
            p.Falls.Sort();
            GD.Print($"sweep | doors | {name}: {p.Spots} spots, the ground falling {p.Falls[p.Falls.Count / 2]:F2} m under it (the middle one; {p.Falls[p.Falls.Count * 9 / 10]:F2} m at nine in ten), {p.LevelSpots} of them level enough to sit on the lowest, {p.Falls.Count(f => f > 6f)} falling over 6 m, {p.Falls[^1]:F1} m the most");
            GD.Print($"sweep | doors |   as built: {p.Built}");
            GD.Print($"sweep | doors |   the other metre: {p.Other}");
            GD.Print($"sweep | doors |   the better of the two: {p.Better}; {p.Turned} bases moved");
            GD.Print($"sweep | doors |   (on the level ones: {p.Level})");
        }
    }
}
