using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Physics.Engine;
using Godot;
using Slice.Arms;
using Slice.Items;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A spent round slows and drops (7h; owner, 21 Dec: "Slow and drop"; "Rockets explode once their burn ends."): an unpropelled
/// round fired level holds its speed over most of its range, slows sharply over the last leg and drops, its harm falling with its
/// speed, and ends on the ground, never in the air; a rocket goes off where its burn ends; a beam keeps its speed and its reach.
/// --spent runs this alone; --shots=FOLDER pictures a round in its last leg going past the sleeper.
/// </summary>
public partial class ShotFeelTest
{
    IEnumerable<int> Spent(Game.Game game, Driver drive)
    {
        GD.Print("-- a spent round slows and drops --");
        var rows = game.Zone.Data.Arms.All.Concat(game.Zone.Data.Mounts.All).ToList();
        bool Unpropelled(WeaponDef d) => d.Class == DamageClass.Kinetic && d.Delivery is Delivery.Bolt or Delivery.Pellets && d.Swarm == null;
        var rounds = rows.Where(Unpropelled).ToList();
        var none = rows.Where(d => d.Delivery is Delivery.Bolt && (d.Class == DamageClass.Energy || d.Ammo == "rocket")).ToList();
        Check(rounds.Count >= 10 && rounds.All(d => d.Spent != null) && none.Count >= 6 && none.All(d => d.Spent == null),
            $"every unpropelled round is spent at its range's end ({string.Join(", ", rounds.Select(d => $"{d.Id} {d.Spent?.Hold:F2}/{d.Spent?.End:F2}"))}); rockets and energy are not ({string.Join(", ", none.Where(d => d.Spent != null).Select(d => d.Id).DefaultIfEmpty("none"))} spent)");

        foreach (string id in new[] { "line-rifle", "mount-gatling" })
            foreach (int x in Level(game, drive, rows.First(d => d.Id == id))) yield return x;
        foreach (int x in Burn(game, rows.First(d => d.Id == "shoulder-tube"))) yield return x;
        foreach (int x in Beam(game, rows.First(d => d.Id == "beam-rifle"))) yield return x;
    }

    /// <summary>One round fired level over clear ground, its last leg going past the sleeper 10 m off: logged, and pictured.</summary>
    IEnumerable<int> Level(Game.Game game, Driver drive, WeaponDef d)
    {
        ArmsHost arms = game.Arms;
        double max = game.Suit.Sim.Data.Vitals.Health.Max;
        float reach = d.Speed * d.Life;
        Vector3 eye = game.Survivor.WorldEye();
        Vector3 dir = Vector3.Zero, from = Vector3.Zero;
        bool clear = false;
        for (int pass = 0; pass < 2 * 24 && !clear; pass++)
        {
            int k = pass % 24;
            bool seen = pass < 24; // first round: the eye sees the last leg go by (for the picture); then any clear line
            Vector3 way = new Vector3(MathF.Cos(k * MathF.Tau / 24f), 0f, MathF.Sin(k * MathF.Tau / 24f));
            Vector3 side = way.Cross(Vector3.Up);
            foreach (float up in new[] { 3f, 12f, 30f, 60f })
            {
                Vector3 o = eye + side * 10f + Vector3.Up * up - way * (reach * 0.92f);
                Vector3 low = way.Rotated(side, -d.Spread * MathF.PI / 180f);
                if (Ground(o).Y > o.Y - 3f || !Over(o, low, reach)) continue;
                if (arms.Sweep(o.ToNumerics(), (o + way * reach).ToNumerics(), null, 0, 1f, out _) || arms.Sweep(o.ToNumerics(), (o + low * reach).ToNumerics(), null, 0, 1f, out _)) continue;
                if (seen && arms.Sweep(eye.ToNumerics(), (o + way * (reach * 0.93f)).ToNumerics(), game.Local, game.Local.Id, 1f, out _)) continue;
                (dir, from, clear) = (way, o, true);
                break;
            }
        }
        if (!clear) throw new InvalidOperationException($"SET-UP MISS: no clear line {reach:F0} m long for the {d.Name}'s round, level, its end beside the sleeper, on 24 bearings at 3 to 60 m up");
        drive.Face(from + dir * (reach * 0.93f));
        for (int i = 0; i < 20; i++) { game.Suit.Vitals.Health = max; yield return 0; }

        string was = Struck(arms);
        arms.FireFrom(d, from, dir, 0f, null);
        Shot[] shots = arms.Pool.Shots;
        int slot = -1;
        for (int k = 0; k < shots.Length; k++) if (shots[k].Live && shots[k].Def == d && shots[k].Age == 0f) slot = k;
        if (slot < 0) throw new InvalidOperationException($"SET-UP MISS: the {d.Name}'s round never left the muzzle (the shot pool full?)");
        int id = shots[slot].Id;
        Vector3 start = shots[slot].Pos.ToGodot(), line = shots[slot].Vel.ToGodot().Normalized();
        float v0 = shots[slot].Vel.Length(), harm0 = shots[slot].Damage;
        // (how far along its line it is, its speed, how far below its line, its harm, how high off the ground)
        var log = new List<(float Along, float Speed, float Below, float Harm, float Up)>();
        Vector3 last = start;
        float age = 0f;
        bool pictured = false;
        for (int i = 0; i < 60 * 40 && shots[slot].Id == id && shots[slot].Live; i++)
        {
            game.Suit.Vitals.Health = max;
            Vector3 p = shots[slot].Pos.ToGodot();
            Vector3 off = p - start;
            float along = off.Dot(line);
            log.Add((along, shots[slot].Vel.Length(), (start + line * along - p).Y, shots[slot].Damage, p.Y - Ground(p).Y));
            (last, age) = (p, shots[slot].Age);
            if (!pictured && _shots != null && along >= reach * 0.92f) { Shoot($"spent-{d.Id}.png"); pictured = true; }
            yield return 0;
        }
        (float Along, float Speed, float Below, float Harm, float Up) At(float share) => log.FirstOrDefault(r => r.Along >= reach * share, log[^1]);
        string Row(float share) { var r = At(share); return $"{share:P0} {r.Speed:F0} m/s {r.Below:F1} m down"; }
        GD.Print($"      [spent] {d.Id}: {string.Join(", ", new[] { 0.25f, 0.5f, 0.75f, d.Spent.Hold, 0.9f, 1f }.Select(Row))}; it ended {log[^1].Along:F0} m out, {log[^1].Up:F1} m up, {age:F2} s");

        var half = At(0.5f);
        var held = At(d.Spent.Hold);
        Check(half.Speed >= v0 * 0.93f && held.Speed >= v0 * (d.Spent.Keep - 0.03f) && held.Below < 0.5f + d.Gravity * 9.8f * d.Life,
            $"the {d.Name}'s round fired level holds its speed over most of its range: {half.Speed / v0:P0} of its {v0:F0} m/s at half its {reach:F0} m, {held.Speed / v0:P0} at {d.Spent.Hold:P0} of it, {held.Below:F1} m below its line");
        var end = At(1f);
        Check(end.Along >= reach * 0.99f && MathF.Abs(end.Speed / v0 - d.Spent.End) < 0.08f && end.Below > held.Below + 0.1f,
            $"then over its last leg it slows sharply and drops: {end.Speed / v0:P0} of its speed at its range's end (its row's {d.Spent.End:P0}), {end.Below:F1} m below its line");
        Check(end.Harm < harm0 && MathF.Abs(end.Harm / harm0 - end.Speed / v0) < 0.1f,
            $"its harm falls with its speed: {harm0:F0} at the muzzle, {end.Harm:F0} spent ({end.Harm / harm0:P0})");
        // It ends where it meets something: the ground, or on the way down a tree or a rock (a tally of what shots met moved).
        bool landed = shots[slot].Id != id || !shots[slot].Live, met = Struck(arms) != was;
        Check(landed && (log[^1].Up < 2f || met) && age < d.Life + d.Spent.Fall - 0.1f,
            $"it ends on the ground, never in the air: {(landed ? "gone" : "still flying")} {log[^1].Along:F0} m out, {log[^1].Up:F1} m off the ground where it was last{(met ? " (it met something)" : "")}, {age:F2} s after it left (its life {d.Life:F2} s)");
    }

    /// <summary>Is a line a metre or more over the ground all along it? (A sweep asks only at its two ends where the ground has no collision: a crest between stops the round.)</summary>
    bool Over(Vector3 from, Vector3 way, float far)
    {
        for (float s = 0f; s <= far; s += 3f)
            if (from.Y + way.Y * s < Ground(from + way * s).Y + 1f) return false;
        return true;
    }

    /// <summary>A rocket fired up into open sky goes off where its burn ends, in the air.</summary>
    IEnumerable<int> Burn(Game.Game game, WeaponDef d)
    {
        ArmsHost arms = game.Arms;
        double max = game.Suit.Sim.Data.Vitals.Health.Max;
        var (eye, up) = Sky(game, 1.2f, d.Speed * d.Life);
        int blasts = arms.Blasts;
        string was = Struck(arms);
        arms.FireFrom(d, eye + up * 2f, up, 0f, null);
        Shot[] shots = arms.Pool.Shots;
        int slot = -1;
        for (int k = 0; k < shots.Length; k++) if (shots[k].Live && shots[k].Def == d && shots[k].Age == 0f) slot = k;
        if (slot < 0) throw new InvalidOperationException($"SET-UP MISS: the {d.Name}'s rocket never left the tube (the shot pool full?)");
        int id = shots[slot].Id;
        float age = 0f, high = 0f;
        for (int i = 0; i < 60 * 12 && shots[slot].Id == id && shots[slot].Live; i++)
        {
            game.Suit.Vitals.Health = max;
            (age, high) = (shots[slot].Age, shots[slot].Pos.Y - Ground(shots[slot].Pos.ToGodot()).Y);
            yield return 0;
        }
        Check(arms.Blasts > blasts && MathF.Abs(age - d.Life) < 0.05f && high > 20f,
            $"a {d.Name}'s rocket goes off where its burn ends: {arms.Blasts - blasts} blast at {age:F2} s (its burn {d.Life:F2} s), {high:F0} m up in open sky{(Struck(arms) != was ? $"; it met something: {was} before, {Struck(arms)} after" : "")}");
    }

    /// <summary>The arms' tallies of what shots met, to tell what stopped one.</summary>
    static string Struck(ArmsHost a) => $"hits {a.Hits} ground {a.GroundHits} creature {a.CreatureHits} block {a.BlockHits} player {a.PlayerHits} person {a.PersonHits} place {a.PlaceHits} plant {a.PlantHits} wreck {a.WreckHits}";

    /// <summary>
    /// A way up into open sky, climbing so steeply, with nothing in it so far (a tree, a roof): the first clear of a turn of bearings
    /// from the eye, else from over the sleeper's head, higher each round (one under a tree has it fired from over the crown).
    /// </summary>
    static (Vector3 From, Vector3 Way) Sky(Game.Game game, float climb, float far)
    {
        Vector3 eye = game.Survivor.WorldEye(), way = Vector3.Up;
        foreach (float over in new[] { 0f, 8f, 20f, 40f })
            for (int k = 0; k < 24; k++)
            {
                way = (new Vector3(MathF.Cos(k * MathF.Tau / 24f), 0f, MathF.Sin(k * MathF.Tau / 24f)) + Vector3.Up * climb).Normalized();
                Vector3 from = eye + Vector3.Up * over;
                if (!game.Arms.Sweep(from.ToNumerics(), (from + way * far).ToNumerics(), game.Local, game.Local.Id, 1f, out _)) return (from, way);
            }
        return (eye + Vector3.Up * 40f, Vector3.Up);
    }

    /// <summary>A beam's bolt keeps its speed and its reach: never spent.</summary>
    IEnumerable<int> Beam(Game.Game game, WeaponDef d)
    {
        ArmsHost arms = game.Arms;
        var (eye, up) = Sky(game, 1f, d.Speed * d.Life);
        string was = Struck(arms);
        arms.FireFrom(d, eye + up * 1f, up, 0f, null);
        Shot[] shots = arms.Pool.Shots;
        int slot = -1;
        for (int k = 0; k < shots.Length; k++) if (shots[k].Live && shots[k].Def == d && shots[k].Age == 0f) slot = k;
        if (slot < 0) throw new InvalidOperationException($"SET-UP MISS: the {d.Name}'s bolt never left the muzzle (the shot pool full?)");
        int id = shots[slot].Id;
        Vector3 start = shots[slot].Pos.ToGodot();
        float v0 = shots[slot].Vel.Length(), slowest = v0, harm0 = shots[slot].Damage, harm = harm0, flew = 0f, age = 0f;
        for (int i = 0; i < 60 * 6 && shots[slot].Id == id && shots[slot].Live; i++)
        {
            (slowest, harm, flew, age) = (MathF.Min(slowest, shots[slot].Vel.Length()), shots[slot].Damage, shots[slot].Pos.ToGodot().DistanceTo(start), shots[slot].Age);
            yield return 0;
        }
        Check(slowest >= v0 * 0.999f && harm == harm0 && flew >= d.Speed * d.Life * 0.97f,
            $"a {d.Name}'s bolt keeps its speed and its reach: {slowest:F1} of {v0:F1} m/s at its slowest, its harm {harm:F0} of {harm0:F0}, {flew:F0} m in {age:F2} s{(Struck(arms) != was ? $"; it met something: {was} before, {Struck(arms)} after" : "")}");
    }
}
