using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Poi;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The bunker under its mound and the panels over it: the ground whole over every room but for their pole, and what the sun gives it,
/// by day and by night, with a panel gone and with none.
/// </summary>
public partial class BunkerTest
{
    /// <summary>What stands over its mound: its footing's top, its pole and its panels, and nothing else.</summary>
    static bool ThroughMound(Structure s, Int3 c, Block b) =>
        s.TypeOf(b).Function == "solar" || c == new Int3(BuriedPlan.Pole.X, BuriedPlan.RoomTop + 2, BuriedPlan.Pole.Z)
        || c.Z == BuriedPlan.Pole.Z && (c.X == BuriedPlan.Pole.X && c.Y is > BuriedPlan.RoomTop + 2 and <= BuriedPlan.RoomTop + 5 || c == new Int3(BuriedPlan.Pole.X + 1, BuriedPlan.RoomTop + 5, c.Z));

    /// <summary>Every cell of a structure standing where the bunker does whose top is out of the ground over its rooms (its stairwell's are out by its way out).</summary>
    List<(Int3 Cell, Block Block)> Out(Structure s)
    {
        BuriedPlan.Box over = BuriedPlan.Extent;
        bool Up(Int3 c)
        {
            Vector3 top = Game.Bunker.At(new Vector3(c.X, c.Y + 0.5f, c.Z));
            return top.Y > Game.Zone.Grounds.Natural(top.X, top.Z) + 0.01f;
        }
        return s.Blocks().SelectMany(q => s.CellsOf(q.pos, q.block).Select(c => (c, q.block))).Where(q => q.c.Z > over.Z0 && Up(q.c)).ToList();
    }

    /// <summary>Its mound: over every room's roof, only the panels' footing, pole and panels through it, and no ground in a room.</summary>
    void Mounded()
    {
        Structure s = Ruin.Structure;
        var through = Out(s);
        var extra = through.Where(q => !ThroughMound(s, q.Cell, q.Block)).ToList();
        Check(extra.Count == 0 && through.Count == 1 + 3 + 1 + 2 * 6,
            $"nothing comes through the mound over its rooms but its panels' footing, their pole and the panels ({string.Join(", ", through.GroupBy(q => s.TypeOf(q.Block).Id).Select(g => $"{g.Count()} cells of {g.Key}"))}{(extra.Count == 0 ? "" : $"; and {string.Join(", ", extra.Take(5).Select(q => $"{s.TypeOf(q.Block).Id} {q.Cell}"))}")})");
        // The same check on it with one other block on its roof up through the mound: it must find that one.
        var also = new Int3(3, BuriedPlan.RoomTop + 2, 0);
        Structure poked = GalHack.Structures.Blueprint.Load(GalHack.Structures.Blueprint.Save(s) + $"\nblock {also.X} {also.Y - 1}..{also.Y} {also.Z} steel\n", s.Catalogue, out var errors);
        var found = poked == null ? new() : Out(poked).Where(q => !ThroughMound(poked, q.Cell, q.Block)).Select(q => q.Cell).ToList();
        Check(errors.Count == 0 && found.SequenceEqual(new[] { also }), $"(and one other block up through it would be found: {(found.Count == 0 ? "none" : string.Join(", ", found))}{string.Concat(errors.Take(2).Select(e => $"; {e}"))})");

        // Nothing rooted in its footing: each tuft near it, in the footing's own frame, its leaves out of it.
        var tufts = Game.Zone.Streamer.CoverNear(Game.Bunker.At(new Vector3(BuriedPlan.Pole.X, 0f, BuriedPlan.Pole.Z)), 8f).Select(t => Ruin.Node.ToLocal(t.Root) - new Vector3(BuriedPlan.Pole.X, 0f, BuriedPlan.Pole.Z)).ToList();
        float nearest = tufts.Select(t => new Vector2(MathF.Max(0f, MathF.Abs(t.X) - 0.5f), MathF.Max(0f, MathF.Abs(t.Z) - 0.5f)).Length()).DefaultIfEmpty(float.PositiveInfinity).Min();
        Check(nearest >= PlanetSurface.Terrain.CoverBuilder.Reach, $"no plant roots in the panels' footing or within a leaf's reach of it ({tufts.Count} tufts within 8 m, the nearest {nearest:F2} m off; a leaf's reach {PlanetSurface.Terrain.CoverBuilder.Reach} m)");

        float least = float.MaxValue;
        var inside = new List<string>();
        foreach (BuriedPlan.Room r in BuriedPlan.Rooms)
        {
            BuriedPlan.Box w = r.Walls;
            for (float x = w.X0; x <= w.X1 + 0.01f; x += 0.5f)
            for (float z = w.Z0; z <= w.Z1 + 0.01f; z += 0.5f)
            {
                Vector3 roof = Game.Bunker.At(new Vector3(x, BuriedPlan.RoomTop + 0.5f, z));
                least = MathF.Min(least, Game.Zone.Grounds.Natural(roof.X, roof.Z) - roof.Y);
            }
            for (float x = r.X0 - 0.45f; x <= r.X1 + 0.46f; x += 0.45f)
            for (float z = r.Z0 - 0.45f; z <= r.Z1 + 0.46f; z += 0.45f)
            for (float y = 0.55f; y < BuriedPlan.RoomTop - 0.5f; y += 0.45f)
                if (Game.Zone.Grounds.Solid(Game.Bunker.At(new Vector3(x, y, z)))) inside.Add($"({x:F1}, {y:F1}, {z:F1})");
        }
        Check(least >= PoiSiting.Cover - 0.01f, $"its mound covers every one of its {BuriedPlan.Rooms.Length} rooms, {least:F2} m of ground over their roofs at the least ({PoiSiting.Cover} its cover)");
        Check(inside.Count == 0, $"no ground stands inside a room{(inside.Count == 0 ? "" : $": at {string.Join(", ", inside.Take(5))} ({inside.Count} points)")}");
    }

    /// <summary>The sleeper, up on the mound, walks under the panels either side of their pole.</summary>
    IEnumerable<int> Under()
    {
        foreach (int x in Play.Drive.ClimbOut(Game.Bunker)) yield return x;
        Vector3 At(float x, float z) { Vector3 p = Game.Bunker.At(new Vector3(x, 0f, z)); return Game.Zone.Grounds.NaturalAt(p.X, p.Z); }
        Structure s = Ruin.Structure;
        // The lowest of what hangs over the ground there: read off the parts as drawn and collided with.
        float clear = float.MaxValue, tall = Player.Survivor.Height;
        foreach (var (pos, b) in s.Blocks().Where(q => ThroughMound(s, q.pos, q.block) && (q.pos.X, q.pos.Z) != BuriedPlan.Pole).ToList())
            foreach (var part in s.LookOf(b).Parts)
            {
                Aabb box = SeatedTest.PartBox(s, pos, b, part);
                Vector3 low = Game.Bunker.At(new Vector3(box.GetCenter().X, box.Position.Y, box.GetCenter().Z));
                clear = MathF.Min(clear, low.Y - Game.Zone.Grounds.Natural(low.X, low.Z));
            }
        Check(clear >= 2.2f, $"its panels and their pole's arm hang {clear:F2} m over the mound at the lowest, clear over a head");
        foreach (float x in new[] { BuriedPlan.Pole.X - 1.1f, BuriedPlan.Pole.X + 1.6f })
        {
            Vector3 from = At(x, 2.6f), to = At(x, -2.6f);
            foreach (int t in Play.Drive.WalkTo(from, 0.4f, 40f, dig: false)) { Keep(); yield return t; }
            bool there = Game.Survivor.WorldFeet.DistanceTo(from) < 0.8f;
            foreach (int t in Play.Drive.WalkTo(to, 0.4f, 8f, sprint: false, dig: false, hop: false)) yield return t;
            Check(there && Game.Survivor.WorldFeet.DistanceTo(to) < 0.8f, $"the sleeper ({tall:F2} m) walks under the panel at x {x:F1}, standing up ({(there ? "from" : "never got to")} its back edge; {Game.Survivor.WorldFeet.DistanceTo(to):F2} m from its front at the end)");
        }
        foreach (int x in Play.Drive.ClimbIn(Game.Bunker)) yield return x;
    }

    /// <summary>What its devices and its bank's leak take, MW.</summary>
    double Takes => Ruin.Power.DrawMW + Ruin.Power.CapacityMJ * Ruin.Power.Rules.LeakPerHour / 3600;

    /// <summary>Its bank and its fuel over a while of its world's clock: the energy the bank gained and what the generator burnt, MJ, and what the sun and its devices would make of it.</summary>
    IEnumerable<int> Over(int ticks, Action<(double Gained, double Burnt, double Sun, double Takes)> tell)
    {
        StructurePower p = Ruin.Power;
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        double charge = p.ChargeMJ, units = p.FuelUnits, from = Game.Clock, sun = 0, takes = 0;
        for (int i = 0; i < ticks; i++)
        {
            double at = Game.Clock;
            Keep();
            yield return 0;
            sun += p.SolarNowMW * (Game.Clock - at);
            takes += Takes * (Game.Clock - at);
        }
        tell((p.ChargeMJ - charge, (units - p.FuelUnits) * p.Rules.FuelUnitMJ, sun, takes));
    }

    /// <summary>How high its world's own sun stands over it (1 straight up, below 0 set), now or at a moment in days.</summary>
    double SunHeight(double? days = null) => Ruin.Zone.ToSunAt(Ruin.Body.WorldPosition.ToGodot(), days ?? Ruin.Zone.Days).Y;

    /// <summary>The moment in the next 40 days, to the hour, that its sun stands highest over it, or lowest (a moon turns slower than its planet).</summary>
    double Moment(bool high) => Enumerable.Range(0, 40 * 24).Select(k => Math.Floor(Ruin.Zone.Days) + k / 24.0).MaxBy(d => high ? SunHeight(d) : -SunHeight(d));

    /// <summary>STAGING: night over it, set back to its middle as the sun comes up: its panels give nothing.</summary>
    void Night()
    {
        if (SunHeight() > -0.02) Harness.Days(Ruin.Zone, Moment(false));
    }

    /// <summary>The sun on its panels where it stands: by day they charge its bank and spare its fuel, by night they give nothing.</summary>
    IEnumerable<int> Sunned(string label = "")
    {
        StructurePower p = Ruin.Power;
        SurfaceZone zone = Ruin.Zone;
        Check(p.SolarMW > 0 && Ruin.Structure.Blocks().Count(q => Ruin.Structure.TypeOf(q.block).Function == "solar") == 2, $"{label}its two panels give {p.SolarMW * 1000:F1} kW in full sun");
        zone.Weather.Sim.Snap(Weather.Model.WeatherKind.Clear);
        foreach (bool day in new[] { true, false })
        {
            Harness.Days(zone, Moment(day));
            foreach (int x in Play.Drive.Wait(10)) yield return x;
            double height = SunHeight();
            string sky = $"the sun {height:F2} high, {p.SolarNowMW * 1000:F1} kW off it against the {Takes * 1000:F1} its devices and its bank's leak take";
            GalHack.Items.Bill fuel = Unfuelled();
            p.ChargeMJ = p.CapacityMJ * 0.5; // STAGING
            (double Gained, double Burnt, double Sun, double Takes) bare = default, fuelled = default;
            foreach (int x in Over(600, r => bare = r)) yield return x;
            Ruin.Storage.AddAll(fuel);
            p.ChargeMJ = p.CapacityMJ; // STAGING
            foreach (int x in Over(600, r => fuelled = r)) yield return x;
            double off = Math.Abs(bare.Gained - (bare.Sun - bare.Takes)), spared = Math.Max(0, fuelled.Takes - fuelled.Sun);
            Check((day || height > 0 ? height > 0 && bare.Sun > 0 : bare.Sun == 0) && off < bare.Takes * 0.03 && Ruin.LifeSupport,
                $"{label}{(day ? "by day its panels charge its bank with no fuel in it" : height > 0 ? "at the sun's lowest, never setting here, they charge it less" : "by night they give it nothing")}: {bare.Gained * 1000:F1} kJ gained in 10 s, {bare.Sun * 1000:F1} off the sun and {bare.Takes * 1000:F1} taken ({sky})");
            Check(Math.Abs(fuelled.Burnt - spared) < fuelled.Takes * 0.03 && (height > 0 ? fuelled.Burnt < fuelled.Takes * 0.999 : fuelled.Burnt > 0),
                $"{label}{(day ? "and its generator burns only for what the sun doesn't give" : "and its generator burns for the rest")}: {fuelled.Burnt * 1000:F1} kJ of fuel in 10 s, {fuelled.Takes * 1000:F1} taken less {fuelled.Sun * 1000:F1} off the sun");
        }
    }

    /// <summary>One of its panels shot off its pole, then the pole shot through: everything below goes on as it was, on its generator.</summary>
    IEnumerable<int> Shot()
    {
        Structure s = Ruin.Structure;
        StructurePower p = Ruin.Power;
        double full = p.SolarMW;
        void Hit(Int3 cell) => Ruin.Hits.Shot(cell, Ruin.ToWorld(StructureBridge.CellCenter(s, cell)).ToNumerics(), System.Numerics.Vector3.UnitY, 1e6f, DamageType.Kinetic);
        bool Runs() => Ruin.Powered && Ruin.LifeSupport && Ruin.Rooms.Sealed.Count() == BuriedPlan.Rooms.Length;
        Int3 panel = s.Blocks().First(q => s.TypeOf(q.block).Function == "solar").pos;
        foreach (var (what, cell, left) in new[] { ("one of its panels", panel, full / 2), ("its pole", new Int3(BuriedPlan.Pole.X, BuriedPlan.RoomTop + 3, BuriedPlan.Pole.Z), 0.0) })
        {
            Hit(cell);
            foreach (int x in Play.Drive.Wait(30)) { Keep(); yield return x; }
            p.ChargeMJ = p.CapacityMJ * 0.5; // STAGING
            (double Gained, double Burnt, double Sun, double Takes) after = default;
            foreach (int x in Over(300, r => after = r)) yield return x;
            Check(!s.Has(cell) && Math.Abs(p.SolarMW - left) < 1e-9 && Runs() && after.Burnt > 0 && after.Gained > 0,
                $"{what} shot away, {p.SolarMW * 1000:F1} kW of panels are left, and the rest runs on its generator, its bank filling, its rooms sealed ({(s.Has(cell) ? "still there" : "gone")}, power {Ruin.Powered}, Life Support {Ruin.LifeSupport}, {Ruin.Rooms.Sealed.Count()} rooms sealed, {after.Gained * 1000:F1} kJ gained and {after.Burnt * 1000:F1} burnt in 5 s)");
        }
    }

    /// <summary>How long its starting fuel and its core's charge keep it all running here, with its panels under a clear sky and a clouded one, and with none, h.</summary>
    void Lasts()
    {
        GalHack.Structures.Catalogue catalogue = Ruin.Structure.Catalogue;
        string text = GalHack.Structures.Blueprint.Save(Ruin.Structure);
        var starting = Game.Zone.Data.Rules.Materials.StartFuel;
        Vector3 at = Ruin.Body.WorldPosition.ToGodot();
        double day = Game.Zone.Seen.DayMinutes * 60, now = Game.Zone.Days;
        double Hours(double sky)
        {
            Structure s = GalHack.Structures.Blueprint.Load(text, catalogue, out _);
            var store = new SharedStorage(Game.Zone.Data.Items, "Lasts", BuildingBridge.StorageCapacity(s));
            foreach (var (id, n) in starting) store.Add(id, n);
            var p = new StructurePower(Ruin.Power.Rules, s, store);
            const double step = 5;
            for (double t = 0; t < 400 * 3600; t += step)
            {
                p.Sun = sky * Math.Clamp(Game.Zone.ToSunAt(at, now + t / day).Y, 0, 1);
                p.Tick(step, true, false, (state, _, b) => state == PowerState.On || state == PowerState.Lit && !b.Off ? 1 : 0);
                if (p.Supply < 1 - 1e-9) return t / 3600;
            }
            return double.PositiveInfinity;
        }
        double none = Hours(0), clear = Hours(1), cloud = Hours(1 - Ruin.Power.Rules.SolarCloudCut);
        Check(none > 0 && clear > none && cloud >= none && cloud <= clear, $"its starting fuel keeps it all running {none:F1} h with no sun, {cloud:F1} h with its panels under full cloud and {clear:F1} h under a clear sky (its days {day / 60:F0} min, its draw {Ruin.Power.DrawMW * 1000:F1} kW)");
    }
}
