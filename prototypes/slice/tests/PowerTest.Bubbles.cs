using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The shield bubbles (F32): one round each generator, its size power.json's; what crosses one from outside is that bubble's, and what
/// starts inside it or lies outside every one is not; shot to nothing it breaks its own generator alone; two whose edges meet both fry if
/// both grow or both stand whole, only the growing one if the other stands; and one wholly inside another lives.
/// </summary>
public partial class PowerTest
{
    /// <summary>A hit as a shot's that comes from outside: what its first bubble, if any, leaves of it lands on the block.</summary>
    static void Struck(Vessel v, Int3 at, float damage)
    {
        N.Vector3 point = v.ToWorld(StructureBridge.CellCenter(v.Structure, at)).ToNumerics();
        if (v.Power.Bubbles.FirstOrDefault(b => b.Up) is { } bubble) damage = v.Hits.Absorb(bubble, damage, point);
        v.Hits.Shot(at, point, N.Vector3.UnitY, damage, DamageType.Kinetic);
    }

    /// <summary>The meeting of two ovaloids, against a fine net of points over one's surface seen from the other.</summary>
    void Edges()
    {
        GD.Print("-- shield bubbles: where edges meet --");
        var rng = new Random();
        float F(float lo, float hi) => lo + rng.NextSingle() * (hi - lo);
        N.Quaternion Turn() => N.Quaternion.Normalize(new(F(-1, 1), F(-1, 1), F(-1, 1), F(-1, 1)));
        Ovaloid Any()
        {
            float r = F(4f, 40f);
            return new(new(F(-40, 40), F(-40, 40), F(-40, 40)), Turn(), new(0.6f * r, 0.6f * r, r));
        }
        int wrong = 0, met = 0, apart = 0, inside = 0;
        const int Pairs = 3000;
        for (int i = 0; i < Pairs; i++)
        {
            Ovaloid a = Any(), b = Any();
            float near = float.MaxValue, far = 0f;
            for (int u = 0; u <= 48; u++)
                for (int w = 0; w < 96; w++)
                {
                    float lat = MathF.PI * u / 48f, lon = MathF.Tau * w / 96f;
                    var on = new N.Vector3(MathF.Sin(lat) * MathF.Cos(lon), MathF.Sin(lat) * MathF.Sin(lon), MathF.Cos(lat)) * b.Half;
                    float d = a.Unit(b.Centre + N.Vector3.Transform(on, b.Turn)).Length();
                    (near, far) = (MathF.Min(near, d), MathF.Max(far, d));
                }
            bool meets = near <= 1f && far >= 1f, close = MathF.Abs(near - 1f) < 0.02f || MathF.Abs(far - 1f) < 0.02f; // (the net is no finer)
            if (meets) met++;
            else if (near > 1f) apart++;
            else inside++;
            if (!close && (a.Meets(b) != meets || b.Meets(a) != meets)) wrong++;
        }
        Check(wrong == 0 && met > 0 && apart > 0 && inside > 0, $"of {Pairs} pairs of bubbles of any size and turn, {met} meet, {apart} are clear of each other or round one another and {inside} lie one inside the other: {wrong} told wrong");
    }

    /// <summary>A keel of plates along z, held in the air, with shield generators at places along it: enough bank to raise them all.</summary>
    public static Vessel Keel(Game.Game game, Vector3 at, int length, params (string Id, int Z)[] shields)
    {
        var blocks = new List<string> { $"0 0 1..{length} iron-plated", "-1 0 0 container-t1", "1 0 0 generator-t1" };
        blocks.AddRange(shields.Select(s => $"0 1 {s.Z} {s.Id}"));
        blocks.AddRange(Enumerable.Range(0, 3).Select(i => $"{-4 - 3 * i} 0 0 capacitor-t2"));
        Vessel v = Vessel.SpawnBase(game.Zone, TestRows.Ours(Build(GameData.Shared, blocks.ToArray())), at.ToNumerics(), 0f);
        v.Storage.Add("fold-crystal", 8);
        v.Power.ChargeMJ = v.Power.CapacityMJ; // STAGING: charged
        return v;
    }

    /// <summary>A round of so much harm to a block, flying straight down at one of its plates from so far over it.</summary>
    IEnumerable<int> Round(Vessel v, Int3 plate, float over, float harm)
    {
        WeaponDef d = _game.Arms.Table.All.First(w => w.Delivery == Delivery.Bolt && w.Blast == null && w.Bounce == null && w.Arc == null && w.Homing == null && w.Swarm == null && w.Blocks > 0f && w.Speed > 60f);
        N.Vector3 at = v.ToWorld(StructureBridge.CellCenter(v.Structure, plate)).ToNumerics(), from = at + N.Vector3.UnitY * over;
        int slot = _game.Arms.Pool.Spawn(d, 0, from, -N.Vector3.UnitY * d.Speed, harm / d.Blocks);
        for (int t = 0; t < 120 && _game.Arms.Pool.Shots[slot].Live; t++) yield return 0;
        foreach (int x in _drive.Wait(2)) yield return x;
    }

    IEnumerable<int> Bubbles(GameData data)
    {
        GD.Print("-- shield bubbles --");
        const string T1 = "shield-t1";
        ShieldBlock figures = data.Power.Shields[T1];
        Vector3 site = _game.Survivor.WorldFeet + Vector3.Up * 120f; // (clear of the ground, its trees and each other)
        Vessel v = Keel(_game, site, 40, (T1, 4), (T1, 36));
        StructurePower p = v.Power;
        Structure s = v.Structure;
        foreach (int x in _drive.Wait(30)) yield return x;
        ShieldBubble fore = p.Bubbles[0], aft = p.Bubbles[1];
        double young = fore.Grown;
        foreach (int x in _drive.Wait((int)(60 * data.Power.ShieldGrowSeconds) + 10)) yield return x;
        Check(young is > 0 and < 0.5 && fore.Grown == 1 && aft.Grown == 1 && fore.Half.Z == (float)figures.Reach && MathF.Abs(fore.Half.X - 0.6f * fore.Half.Z) < 1e-3f && fore.Half.X == fore.Half.Y,
            $"each of two generators throws its own bubble, {young:P0} grown half a second on and whole after {data.Power.ShieldGrowSeconds:F0} s: {fore.Half.Z:F0} m along the craft each way, {fore.Half.X:F1} m across");
        ShieldShell[] shells = v.Node.GetChildren().OfType<ShieldShell>().ToArray();
        Check(shells.Length == 2 && shells.All(h => h.Visible && h.Scale.IsEqualApprox(h.Bubble.Half.ToGodot()) && h.Position.IsEqualApprox(h.Bubble.Centre.ToGodot())), "each is drawn round its generator at the size it stops shots at");

        p.ShieldHp = p.ShieldMaxHp; // STAGING: full
        Int3 under = new(0, 0, 8), between = new(0, 0, 20);
        float plate = s.Get(under).Hp;
        foreach (int x in Round(v, under, 40f, 100f)) yield return x;
        Check(fore.Hp < figures.Hp && aft.Hp == figures.Hp && s.Get(under).Hp == plate, $"a round at a plate under the first: that bubble takes it ({figures.Hp - fore.Hp:F0} down, already building up), the other and the plate untouched");
        foreach (int x in Round(v, between, 40f, 100f)) yield return x;
        Check(!s.Has(between) || s.Get(between).Hp < plate, "one at a plate between them, outside both: it hits the plate");
        foreach (int x in Round(v, under, 4f, 100f)) yield return x;
        Check(!s.Has(under) || s.Get(under).Hp < plate, "one fired from inside the first bubble at the same plate: it hits it");

        Int3 near = new(0, 0, 10);
        foreach (int x in Round(v, near, 40f, (float)figures.Hp + 100f)) yield return x;
        Int3 first = fore.Cell, last = aft.Cell;
        Check(s.Get(first).Broken && !s.Get(last).Broken && p.Bubbles.Count == 1 && p.ShieldUp && s.Get(near).Hp < plate,
            "one past what the first holds takes it to nothing: its generator breaks and the rest of the round hits the plate; the second bubble holds");
        foreach (var (id, n) in v.Hits.RepairBill(first)) v.Storage.Add(id, n);
        v.Hits.Repair(first);
        foreach (int x in _drive.Wait(30)) yield return x;
        Check(p.BubbleAt(first) is { Up: true, Grown: < 1 }, "repaired, its bubble grows out again from nothing");
        _game.Zone.Remove(v);

        // Too close together, two fry as they grow; one wholly inside a bigger one lives.
        v = Keel(_game, site, 40, (T1, 4), (T1, 24));
        foreach (int x in _drive.Wait(240)) yield return x;
        Check(v.Structure.Blocks().Count(b => v.Structure.TypeOf(b.block).Function == "shield" && b.block.Broken) == 2 && !v.Power.ShieldUp, "two generators 20 m apart on one keel: their bubbles' edges meet as they grow, and both generators fry");
        _game.Zone.Remove(v);
        v = Keel(_game, site, 40, ("shield-t2", 20));
        foreach (int x in _drive.Wait(240)) yield return x;
        Vessel within = Keel(_game, site + new Vector3(0f, -8f, 20f), 4, (T1, 2));
        foreach (int x in _drive.Wait(240)) yield return x;
        bool Whole(Vessel of) => of.Power.Bubbles.Count == 1 && of.Power.Bubbles[0] is { Up: true, Grown: 1 };
        Check(Whole(v) && Whole(within), "a craft's Shield T1 switched on wholly inside a bigger craft's Shield T2 bubble: no edges meet, and both hold");

        // And on two structures: the second comes up beside the first, then is there whole, as though it had flown up.
        Vessel beside = Keel(_game, site + new Vector3(20f, 0f, 20f), 4, (T1, 2));
        foreach (int x in _drive.Wait(240)) yield return x;
        Check(beside.Power.Bubbles.Count == 0 && Whole(v) && Whole(within), "another structure's bubble grows into the bigger one's edge: its own generator fries, and the two that stood still stand");
        _game.Zone.Remove(beside);
        beside = Keel(_game, site + new Vector3(20f, 0f, 20f), 4, (T1, 2));
        beside.Power.ShieldHp = beside.Power.ShieldMaxHp; // STAGING: whole at once
        foreach (int x in _drive.Wait(10)) yield return x;
        Check(beside.Power.Bubbles.Count == 0 && v.Power.Bubbles.Count == 0 && Whole(within), "whole when its edge meets the bigger one's: both those generators fry, and the one inside is left");
        _game.Zone.Remove(beside);
        _game.Zone.Remove(within);
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }
}
