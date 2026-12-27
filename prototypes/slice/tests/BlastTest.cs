using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Arms;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using Weather.Model;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A blast is stopped by what stands between (T4.1): one bolt on the ground over the start bunker broke all four of its cryopods through
/// five metres of earth. Now a bolt over a bunker leaves its pods whole; under an ordinary roof a pod lives by what the roof takes, with a
/// hole over it the bolt comes in; and a rocket going off at a wall harms whoever is behind it less than whoever is as far before it,
/// until the hole it blew lets the next one through.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/BlastTest.tscn [-Extra '--seed=N','--type=K'] [-Window]
/// </summary>
public partial class BlastTest : FocusScene
{
    protected override double WatchdogMinutes => 8;

    /// <summary>A storm's bolt: its harm to a person at its middle, and how far it reaches, m (weather's own figures).</summary>
    const float BoltHarm = 45f, BoltReach = 7f;

    Game.Game _game;
    SurfaceZone Zone => _game.Zone;
    Vector3 _sky;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        Quiet(_game);
        _game.Mode = GameMode.Creative;
        _sky = _game.Start + Vector3.Up * 80f;
        foreach (int x in Bunker()) yield return x;
        foreach (int x in Roofs()) yield return x;
        foreach (int x in Walls()) yield return x;
        Cost();
    }

    static Int3 P(int x, int y, int z) => new(x, y, z);

    void Bolt(Vessel v, Vector3 at) => v.Hits.OnWeather(new WeatherEvent(WeatherEventKind.LightningStrike, 0, at, default, BoltHarm, BoltReach));

    /// <summary>The blocks of a kind it has, and the hit points they have among them.</summary>
    static (int Count, float Hp) Pods(Vessel v)
    {
        var pods = v.Structure.Blocks().Where(b => v.Structure.TypeOf(b.block).Function == "cryopod").ToList();
        return (pods.Count, pods.Sum(b => b.block.Hp));
    }

    /// <summary>A bolt on the ground right over each of the start bunker's pods.</summary>
    IEnumerable<int> Bunker()
    {
        Vessel v = _game.Bunker.Ruin;
        var was = Pods(v);
        float least = float.MaxValue;
        foreach (Int3 cell in v.Pods.Keys.ToList())
        {
            Vector3 pod = v.ToWorld(StructureBridge.CellCenter(v.Structure, cell)), over = new(pod.X, Zone.Grounds.Top(pod.X, pod.Z), pod.Z);
            least = MathF.Min(least, over.Y - pod.Y);
            Bolt(v, over);
            for (int i = 0; i < 3; i++) yield return 0;
        }
        var now = Pods(v);
        Check(was.Count > 0 && now == was, $"lightning on the ground over a buried bunker leaves its cryopods whole ({now.Count} of {was.Count} stand, with {now.Hp:F0} of {was.Hp:F0} hit points; their feet {least:F1} m down at the least)");
    }

    /// <summary>A cryopod on a floor, posts at its corners, under a roof, under none, or under one with a hole over the pod.</summary>
    internal static Structure HutOf(Catalogue cat, string name, bool roof, bool hole)
    {
        var d = new Designer(cat, name, CoreMode.Base);
        d.Fill(P(-3, 0, -3), P(3, 0, 3), "iron-plated");
        foreach (int x in new[] { -3, 3 }) foreach (int z in new[] { -3, 3 }) d.Fill(P(x, 1, z), P(x, 4, z), "iron-plated");
        if (roof) d.Fill(P(-3, 5, -3), P(3, 5, 3), "iron-plated");
        if (hole) d.Carve(P(0, 5, 0), P(0, 5, 1));
        d.Put("core", P(2, 1, 2));
        d.Put("cryopod", P(0, 1, 0));
        d.S.DirtyChunks.Clear();
        return d.S;
    }

    /// <summary>Three alike in the sky (STAGING: nothing else near), a pod on a floor under a roof on posts, under none, and under one with a hole over it: a bolt on each at its roof's height.</summary>
    IEnumerable<int> Roofs()
    {
        Vessel Hut(string name, bool roof, bool hole, int k) => Vessel.SpawnBase(Zone, TestRows.Ours(HutOf(Zone.Data.Catalogue, name, roof, hole)), (_sky + new Vector3(30f * k, 0f, 0f)).ToNumerics(), 0f);
        Vessel under = Hut("Under a roof", true, false, 0), open = Hut("Under no roof", false, false, 1), holed = Hut("Under a holed roof", true, true, 2);
        for (int i = 0; i < 5; i++) yield return 0;
        float whole = Pods(under).Hp;
        foreach (Vessel v in new[] { under, open, holed }) Bolt(v, v.ToWorld(new N.Vector3(0f, 5.5f, 0f)));
        for (int i = 0; i < 5; i++) yield return 0;
        var (a, b, c) = (Pods(under), Pods(open), Pods(holed));
        Check(whole > 0f && a.Count == 1 && a.Hp == whole && b.Hp < whole, $"a cryopod under an ordinary roof lives through the bolt that strikes it ({a.Hp:F0} of {whole:F0} hit points; {b.Hp:F0} where there is no roof)");
        Check(c.Hp < whole && MathF.Abs(c.Hp - b.Hp) < 0.5f, $"and with a hole in the roof over it the bolt comes in ({c.Hp:F0} hit points, {b.Hp:F0} with no roof)");
        foreach (Vessel v in new[] { under, open, holed }) Zone.Remove(v);
        yield return 0;
    }

    /// <summary>A rocket at a wall, one of ours three metres before it, then three metres behind, then behind the hole it left.</summary>
    IEnumerable<int> Walls()
    {
        var d = new Designer(Zone.Data.Catalogue, "Wall", CoreMode.Base);
        d.Fill(P(-7, 0, -5), P(7, 0, 5), "combat-plated");
        d.Fill(P(0, 1, -5), P(0, 5, 5), "concrete-plated");
        d.Put("core", P(7, 1, 5));
        d.S.DirtyChunks.Clear();
        Vessel v = Vessel.SpawnBase(Zone, TestRows.Ours(d.S), (_sky + new Vector3(0f, 0f, 60f)).ToNumerics(), 0f);
        WeaponDef rocket = _game.Arms.Table.All.First(w => w.Blast is { Radius: < 5f and > 3.2f, Blocks: >= 5f });
        // Just off the wall's face, a metre over the floor, where the middle of whoever stands there is.
        N.Vector3 at = v.Body.InParentPoint(new N.Vector3(-0.6f, 1.5f, 0f));
        _game.Mode = GameMode.Survival;
        double max = _game.Suit.Sim.Data.Vitals.Health.Max;
        float harm = 0f;
        IEnumerable<int> Strike(float x)
        {
            _game.Survivor.PlaceOutside(v.Body.InParentPoint(new N.Vector3(x, 0.55f, 0f)));
            for (int i = 0; i < 20; i++) { _game.Suit.Vitals.Health = max; yield return 0; }
            float was = _game.Arms.PlayerDamage;
            var s = new Shot { Live = true, Def = rocket, Source = _game.Local.Id, Pos = at, Vel = N.Vector3.UnitX, Damage = rocket.Damage, State = ShotState.Flying };
            _game.Arms.Blast(ref s, at, -N.Vector3.UnitX, rocket.Blast);
            harm = _game.Arms.PlayerDamage - was;
            GD.Print($"  (a {rocket.Name} at the wall, {_game.Survivor.WorldFeet.DistanceTo(at.ToGodot() + Vector3.Down):F2} m from one of ours: {harm:F1} off them; {v.Structure.Blocks().Count(b => v.Structure.TypeOf(b.block).Id == "concrete-plated")} blocks of wall as it went off)");
            for (int i = 0; i < 5; i++) yield return 0;
        }
        foreach (int x in Strike(2.4f)) yield return x;
        float behind = harm;
        foreach (int x in Strike(2.4f)) yield return x;
        float through = harm;
        foreach (int x in Strike(-3.6f)) yield return x;
        float before = harm;
        Check(before > 1f && behind < 0.75f * before, $"a rocket that goes off at a wall harms whoever is behind it less than whoever is as far before it ({behind:F1} off them behind, {before:F1} before)");
        Check(through > behind + 0.5f, $"and the next one comes through the hole it blew ({through:F1} off them, {behind:F1} the first time)");
        _game.Suit.Vitals.Health = max;
        _game.Mode = GameMode.Creative;
        _game.Survivor.PlaceOutside((_game.Start + Vector3.Up * 0.5f).ToNumerics());
        Zone.Remove(v);
        yield return 0;
    }

    /// <summary>What working a blast out costs at the biggest there are: a shell's, and a bolt's, at the bunker and at each place that stands.</summary>
    void Cost()
    {
        var at = Zone.Places.Standing.Where(p => p.Ready).Select(p => (p.Inst.Family.Id, At: p.ToWorld(new Vector3(p.Inst.Blocks.Min.X + p.Inst.Blocks.Size.X * 0.5f, 2f, p.Inst.Blocks.Min.Z + p.Inst.Blocks.Size.Z * 0.5f))))
            .Prepend(("the bunker", _game.Bunker.At(new Vector3(0f, 1f, 0f)))).ToList();
        foreach (var (name, p) in at)
            foreach (var (what, reach, amount) in new[] { ("a shell", 4f, 16875f), ("a bolt", BoltReach, BoltHarm * VesselDamage.LightningToBlocks) })
            {
                var ms = new List<double>();
                for (int k = 0; k < 40; k++)
                {
                    long t = Stopwatch.GetTimestamp();
                    Zone.Blast(p.ToNumerics() + new N.Vector3(k % 5, k / 5 % 3, k / 15), reach, amount);
                    ms.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
                }
                ms.Sort();
                GD.Print($"  (cost: {what} in {name}: {ms[20]:F2} ms in the middle, {ms[^1]:F2} at most)");
            }
    }
}
