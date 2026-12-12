using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using Godot;
using Slice.Arms;
using Slice.Items;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using SurvivalVitals.Model;
using Wildlife;
using static GalHack.Testing.Checks;
using S = GalHack.Structures;
using HitKind = GalHack.Arms.HitKind;

namespace Slice.Tests;

/// <summary>
/// Off the start world the hands, the arms and the suit work as on it, through the world the sleeper is in (root-fix T2.5): its
/// shots fly, step and land in that world's own arms, its creatures fire into it, and the suit feels its air. MoonTest checks them
/// in orbit and on a moon, FoldTest at another star.
/// </summary>
public static class OffWorld
{
    /// <summary>
    /// A raiders' row of hull set beside the sleeper: a pistol's bolts fly in this world's shots and land on it (none fired on the
    /// start world), and the Sleeper tool's blast wears it. In space, float clear of your own hull first: the aim meets the nearest.
    /// </summary>
    public static IEnumerable<int> OnHull(Game.Game g, Driver drive, string where)
    {
        SurfaceZone here = g.Local.Body.Zone;
        ArmsHost arms = here.Arms, home = g.Surface.Arms;
        Vector3 look = g.Survivor.WorldLook(), stood = g.Survivor.WorldFeet;
        // On the ground, where it lies most level round the look (a row on a slope stands metres up, out of the tool's reach).
        float bearing = here.HasGround ? TestRows.Levelest(g, MathF.Atan2(look.Z, look.X), 6f) : MathF.Atan2(look.Z, look.X);
        Vessel row = TestRows.Row(g, Claim.Of(Faction.Reavers), true, bearing, out S.Int3[] cells, 6f, MathF.PI / 2f);
        foreach (int x in drive.Wait(20)) yield return x;
        // A plain block the eye meets first, the row side on (its core, under armour no pistol bolt gets through, may still stand in front).
        S.Int3 aim = cells.FirstOrDefault(c => here.Look(g.Survivor.WorldEye(), (TestRows.FaceOf(g, row, c) - g.Survivor.WorldEye()).Normalized(), 30f, Mask.ShotStop, out Slice.Game.LookHit l) && l.Vessel == row && l.Cell == c, cells[1]);
        Vector3 Face() => TestRows.FaceOf(g, row, aim);
        float Total() => row.Structure.Blocks().Sum(b => b.block.Hp);
        float was = Total();
        int fired = arms.Fired, hits = arms.BlockHits, homeFired = home.Fired, taken = row.Hits.ShotsTaken;
        float onRow = 0f, elsewhere = 0f;
        void Dealt(HitKind kind, object thing, float hp) { if (kind == HitKind.Block) { if (thing == row) onRow += hp; else elsewhere += hp; } }
        arms.Dealt += Dealt;
        foreach (int x in Fire(g, drive, "tack-pistol", Face, 4)) yield return x;
        arms.Dealt -= Dealt;
        float shot = Total();
        Check(arms.BlockHits > hits && shot < was && home.Fired == homeFired,
            $"{where}: a pistol's bolts fly in this world's own shots and land on a raiders' hull: {arms.Fired - fired} fired, {arms.BlockHits - hits} block hits ({onRow:F0} hp dealt to the hull, {elsewhere:F0} elsewhere; it took {row.Hits.ShotsTaken - taken} of them in {row.Hits.Flushes} flushes), {was - shot:F0} hp off ({home.Fired - homeFired} fired on the start world; the hull {row.Body.Position.ToGodot().DistanceTo(g.Survivor.WorldEye()):F1} m off; the probe: {arms.Probe(g.Survivor.WorldEye(), Face())})");
        // In within the tool's reach of it (a slope or a crater may have set it further off than its 6 m): walked to the ground under
        // it, never up on the jetpack (in low gravity a climb flies off), but no nearer than 5 m, past an in-world screen's reach (on the
        // ground the row is a base: its core's screen would take the trigger); floating, and still, in space.
        if (here.HasGround) foreach (int x in drive.WalkTo(here.Grounds.NaturalAt(Face().X, Face().Z), 5f, 20f, sprint: false, dig: false, hop: false)) yield return x;
        else
        {
            foreach (int x in drive.Pilot.FloatTo(Face, 3f, 15f)) yield return x;
            foreach (int x in drive.Pilot.Stop()) yield return x;
        }
        foreach (int x in ToolIn(g, drive, ToolMode.Gather)) yield return x;
        foreach (int x in drive.LookAt(Face(), 6)) yield return x;
        int pulses = g.Tool.Shots;
        foreach (int x in drive.HoldPrimary(Face(), 120)) yield return x;
        Check(Total() < shot && g.Tool.Zone == here, $"{where}: the Sleeper tool's blast wears the hull: {shot - Total():F1} hp off in 2 s from {g.Survivor.WorldEye().DistanceTo(Face()):F1} m (the tool on {g.Tool.Zone.Name}, {g.Tool.Shots - pulses} pulses{(g.MachineScreens.Pointer.Target != null ? ", the trigger on a screen" : "")}; the probe: {arms.Probe(g.Survivor.WorldEye(), Face())})");
        row.Zone.Remove(row);
        if (here.HasGround) foreach (int x in drive.WalkTo(stood, 1f, 20f, sprint: false, dig: false, hop: false)) yield return x; // (back where it stood)
    }

    /// <summary>On a world's ground: the Sleeper tool gathers it, behind the sleeper (clear of the hull and whatever stands ahead), at the ground they stand on (a ledge or a rise too).</summary>
    public static IEnumerable<int> Gathers(Game.Game g, Driver drive, string where)
    {
        Vector3 feet = g.Survivor.WorldFeet, ahead = g.Survivor.WorldLook() with { Y = 0f };
        ahead = ahead.LengthSquared() < 1e-4f ? Vector3.Forward : ahead.Normalized();
        Vector3 ground = feet - ahead * 1.5f;
        foreach (int x in ToolIn(g, drive, ToolMode.Gather)) yield return x;
        int gathered = g.Tool.Gathered.Values.Sum();
        foreach (int x in drive.LookAt(ground, 10)) yield return x;
        foreach (int x in drive.HoldPrimary(ground, 180)) yield return x;
        Check(g.Tool.Gathered.Values.Sum() > gathered,
            $"{where}: the Sleeper tool gathers its ground: +{g.Tool.Gathered.Values.Sum() - gathered} ({string.Join(", ", g.Tool.Gathered.Select(kv => $"{kv.Key} {kv.Value}"))})");
    }

    /// <summary>
    /// A raider with a rifle stood on this world's ground off the sleeper, set on them: it fires its rifle (rounds out of its own
    /// clip, not its fists) through this world's arms, its shots this world's, none of them the start world's.
    /// </summary>
    public static IEnumerable<int> RaiderFires(Game.Game g, Driver drive, Random rng, Vector3 away, string where)
    {
        SurfaceZone here = g.Local.Body.Zone;
        WildlifePatch patch = here.Wildlife;
        ArmsHost arms = here.Arms, home = g.Surface.Arms;
        // One of the start world's raiders (a moon may have no people of its own), stood out on this one.
        Species raider = g.Surface.Wildlife.Life.People.Person((ulong)rng.NextInt64(), PersonRole.Raider, Occupancy.Raider);
        raider.Figure.Prop = "rifle";
        // Out where it can see you: the first spot 14, 9 or 20 m off, on eight bearings round from away, whose line to your eye is clear (else hills, a ledge or a hull hide you).
        away = (away with { Y = 0f }).Normalized();
        Vector3 feet = g.Survivor.WorldFeet, eye = g.Survivor.WorldEye();
        Vector3 Stand(int i)
        {
            Vector3 o = feet + away.Rotated(Vector3.Up, i % 8 * Mathf.Pi / 4f) * new[] { 14f, 9f, 20f }[i / 8];
            return here.Grounds.NaturalAt(o.X, o.Z);
        }
        bool Clear(Vector3 at)
        {
            Vector3 chest = at + Vector3.Up * 1.4f;
            return !here.Look(chest, (eye - chest).Normalized(), chest.DistanceTo(eye) - 0.5f, Mask.ShotStop, out _);
        }
        Vector3 stand = Enumerable.Range(0, 24).Select(Stand).FirstOrDefault(Clear, Stand(0));
        Creature c = patch.Sim.Spawn(raider, patch.PatchLocal(stand));
        c.Nerve = 1f; // (one with the nerve to fight you: hurt, a timid one runs)
        int shots = arms.People.Shots, others = arms.OthersFired, homeShots = home.People.Shots, dropped = arms.People.Dropped;
        double max = g.Suit.Sim.Data.Vitals.Health.Max;
        patch.Sim.Damage(c, 1f, g.Local.Target);
        for (int i = 0; i < 60 * 30 && arms.People.Shots == shots; i++)
        {
            g.Suit.Vitals.Health = max;
            yield return 0;
        }
        SimArms.Kit kit = arms.People.KitOf(c);
        Check(arms.People.Shots > shots && arms.OthersFired > others && kit?.Clip.Fired > 0 && home.People.Shots == homeShots,
            $"{where}: a raider set on you fires its rifle into this world's own shots: {arms.People.Shots - shots} rounds, {kit?.Clip.Fired} out of its clip ({kit?.Clip.Def.Id ?? "no kit"}), {arms.OthersFired - others} flown here, {home.People.Shots - homeShots} on the start world ({c.State}, {WildSim.Flat(c.Position - g.Local.Target.Position).Length():F0} m off; its line clear {kit?.Clear}, masked {kit?.Masked}, {arms.People.Dropped - dropped} bursts dropped off its mark, the last {arms.People.LastHeldOff:F0}° off)");
        g.Suit.Vitals.Health = max;
        patch.Sim.Kill(c, null);
        foreach (int x in drive.Wait(10)) yield return x;
    }

    /// <summary>The suit feels the air of the world the sleeper stands on: that world's own outside at their feet, by its own rules (its temperature range, not the start world's).</summary>
    public static void SuitReadsHere(Game.Game g, string where)
    {
        Suit suit = g.Suit;
        SurfaceZone here = g.Local.Body.Zone;
        Pos at = suit.Sim.Player.Position;
        Exposure felt = suit.World(at, suit.Sim.Time), own = here.Outside(at, suit.Sim.Time, out _);
        var (r, start) = (here.WorldRules, g.Surface.WorldRules);
        Check(Math.Abs(felt.Temperature - own.Temperature) < 1e-6 && Math.Abs(felt.OxygenPercent - own.OxygenPercent) < 1e-6,
            $"{where}: the suit feels this world's own air: {felt.Temperature:F0} °C and {felt.OxygenPercent:F1}% oxygen at the feet (its own {own.Temperature:F0} °C, {own.OxygenPercent:F1}%; its range {r.ColdestC:F0} to {r.HottestC:F0} °C at sea level, the start world's {start.ColdestC:F0} to {start.HottestC:F0} °C)");
    }

    /// <summary>A weapon armed and fired a few times at a point.</summary>
    static IEnumerable<int> Fire(Game.Game g, Driver drive, string weapon, Func<Vector3> at, int shots)
    {
        WeaponTest.Arm(g, weapon);
        foreach (int x in drive.Wait(4)) yield return x;
        foreach (int x in drive.LookAt(at(), 8)) yield return x;
        for (int i = 0; i < shots; i++)
        {
            foreach (int x in drive.Click()) yield return x;
            foreach (int x in drive.Wait(14)) yield return x;
        }
        foreach (int x in drive.Wait(20)) yield return x;
    }

    /// <summary>The Sleeper tool in hand, in a mode.</summary>
    static IEnumerable<int> ToolIn(Game.Game g, Driver drive, ToolMode mode)
    {
        PlayerInventory pack = g.Pack;
        if (!pack.Has("sleeper-tool")) pack.Add("sleeper-tool", 1);
        int slot = Enumerable.Range(0, PlayerInventory.ToolbarSlots).FirstOrDefault(i => pack.Grid[i].Item == "sleeper-tool");
        if (pack.Grid[slot].Item != "sleeper-tool") { pack.Grid[slot].Item = "sleeper-tool"; pack.Grid[slot].Count = 1; pack.Grid.Reconcile(); }
        pack.Selected = slot;
        foreach (int x in drive.Wait(2)) yield return x;
        for (int i = 0; i < 3 && g.Tool.Mode != mode; i++) foreach (int x in drive.Tap(Key.Q)) yield return x;
        foreach (int x in drive.Wait(2)) yield return x;
    }
}
