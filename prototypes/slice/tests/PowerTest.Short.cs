using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using Direction = ShipHandling.Handling.Direction;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// An empty bank (T4.11; owner, 17 Dec: "Think ink of it more like a brown out"): a craft whose shield asks more than its generators
/// make runs its bank to nothing and everything cuts, until the bank holds a little again, its shield building from nothing.
/// </summary>
public partial class PowerTest
{
    /// <summary>A block put on a craft over its centre of mass, as a player puts it on; its cell.</summary>
    static Int3 Fit(Structure s, string id)
    {
        BlockType t = s.Catalogue.Type(id);
        N.Vector3 com = PhysicsSandbox.Bridges.StructureBridge.Mass(s).CenterOfMass / s.Grid.CellSize;
        var (lo, hi) = s.Bounds();
        foreach (Int3 at in from y in Enumerable.Range(lo.Y, hi.Y - lo.Y + 2) from z in Enumerable.Range(lo.Z, hi.Z - lo.Z + 1) from x in Enumerable.Range(lo.X, hi.X - lo.X + 1)
                            let c = new Int3(x, y, z) where !s.Has(c) orderby MathF.Abs(x - com.X) + MathF.Abs(z - com.Z) + 0.1f * MathF.Abs(y - com.Y) select c)
            if (Building.Place(s, at, Building.Make(s, t), Claim.None) == PlaceError.None) return at;
        throw new InvalidOperationException($"no room on {s.Name} for a {id}");
    }

    /// <summary>
    /// A scout with a Shield T1 on it, and no more T1 generators than hold it up here half as much again: of the scouts rolled, the first
    /// one short enough that an even share of what its generators make, lift and shield alike, would not hold it up.
    /// </summary>
    Structure Shielded(GameData data)
    {
        double g = _game.Zone.Physics.Zone.Strength;
        Random rolled = Rolls.From(_game.World.Seed); // (the run's own, so --seed replays them)
        for (int roll = 0; roll < 60; roll++)
        {
            Structure s = Craft(data, rolled.Next(), banked: true);
            Fit(s, "shield-t1");
            foreach (Int3 p in s.Blocks().Where(b => s.TypeOf(b.block).Function == "generator").Select(b => b.pos).ToList())
            {
                if (StructureStats.Compute(s).PowerOut - s.Catalogue.Type("generator-t1").Power < StructureStats.Reserve * StructureStats.Compute(s).HoverMW(CoreMode.Flight, g)) break;
                Block was = s.Get(p);
                s.Clear(p);
                if (Building.Refused(s).Count > 0) s.Set(p, was); // (something hangs on it)
            }
            StructureStats st = StructureStats.Compute(s);
            if (st.PowerOut / (st.HoverMW(CoreMode.Flight, g) + MwOf(s, "shield")) < 0.85 * st.Mass * g / st.Thrust[(int)Dir.PosY]) return s;
        }
        throw new InvalidOperationException("setup: no scout of 60 is short of power");
    }

    /// <summary>
    /// A craft up at 150 m (or so high as given), clear of any cliff, with its sleeper at its controls, its bank and its shield full: put there, its engines lit, as a hull set down can
    /// be wedged in the ground (full thrust and no movement, on test-build too) and what it does aloft is what is looked at.
    /// The sleeper is stood back where they were when it is done with (<see cref="Leave"/>).
    /// </summary>
    IEnumerable<int> Aloft(Structure s, float distance, Action<Vessel> got, float rise = 150f)
    {
        Controls c = _game.Controls;
        _stood = _game.Survivor.WorldFeet;
        Vessel v = null;
        foreach (int x in SetDown(s, distance, set => v = set)) yield return x;
        v.Storage.Add("energy-cell", 200);
        v.Storage.Add("fold-crystal", 20);
        Full(v);
        _game.Survivor.PlaceOutside(v.Body.InParentPosition + N.Vector3.UnitY * 4f);
        _game.Survivor.Sit(v);
        foreach (int x in _drive.Wait(60)) yield return x;
        c.Hold(Key.Space);
        foreach (int x in _drive.Wait(20)) yield return x;
        c.Hold(Key.Space, false);
        v.Body.InParentPosition += N.Vector3.UnitY * rise; // STAGING
        v.Body.InParentVelocity = v.Body.InParentAngularVelocity = N.Vector3.Zero;
        foreach (int x in _drive.Wait(120)) yield return x;
        float up = Height(v);
        if (v.Controller.Frozen || up < 100f) throw new InvalidOperationException($"setup: {v.Name} put up at {rise:F0} m is {up:F1} m up, its controls {(v.Controller.Frozen ? "frozen" : "live")}");
        Full(v);
        got(v);
    }

    Vector3 _stood;

    void Leave(Vessel v)
    {
        _game.Controls.ReleaseAll();
        _game.Survivor.StandUp();
        _game.Zone.Remove(v);
        _game.Survivor.PlaceOutside((_stood + Vector3.Up).ToNumerics());
    }

    /// <summary>
    /// The base a sleeper starts with: a core, a generator, a container and no capacitor. Its core's own charge can't hold its gravity, so
    /// that asks for nothing, and all the core gives out goes to what it can run.
    /// </summary>
    IEnumerable<int> FirstBase(GameData data)
    {
        Structure s = Build(data, "1 0 0 generator-t1", "-1 0 0 container-t1", "0 0 -1 light");
        (s.Mode, s.GravityOn) = (CoreMode.Base, true);
        Vector3 spot = new Playthrough(_game).FlatSpot(_game.Survivor.WorldFeet, 25f, span: 8f);
        Vessel v = Vessel.SpawnBase(_game.Zone, TestRows.Ours(s), (spot + Vector3.Up * 2f).ToNumerics(), 0f);
        v.Storage.Add("biofuel", 10);
        foreach (int x in _drive.Wait(300)) yield return x;
        double gravity = -data.Catalogue.CoreType.Power, fabricator = -data.Catalogue.Type("fabricator-t1").Power;
        Check(v.Powered && !v.GravityHolds && v.Power.DrawMW + fabricator < v.Power.BankMW && !v.Power.Short,
            $"a first base with no capacitor: its gravity ({gravity * 1000:F0} kW) can't hold and draws nothing, so of the {v.Power.BankMW * 1000:F1} kW its core gives out {(v.Power.BankMW - v.Power.DrawMW) * 1000:F1} are left for a Fabricator T1's {fabricator * 1000:F0}");
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>STAGING: its bank and its shield full.</summary>
    static void Full(Vessel v)
    {
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        v.Power.ShieldHp = v.Power.ShieldMaxHp;
    }

    IEnumerable<int> Short(GameData data)
    {
        foreach (int x in FirstBase(data)) yield return x;
        GD.Print("-- short of power: lift first --");
        Vessel v = null;
        foreach (int x in Aloft(Shielded(data), 40f, got => v = got, rise: 500f)) yield return x; // (a heavy one with a big bank falls 150 m in its outages, onto the ground)
        float g = _game.Zone.Physics.Zone.Strength;
        double hover = StructureStats.Compute(v.Structure).HoverMW(CoreMode.Flight, g), shield = MwOf(v.Structure, "shield");
        GD.Print($"    {v.Name}: {StructureStats.Compute(v.Structure).Mass:F1} t at {g:F1} m/s², {v.Power.GeneratorMW:F1} MW of generators for {hover:F2} of hover and {shield:F3} of shield; bank {v.Power.CapacityMJ:F0} MJ");

        // STAGING: the bank nearly out and the shield half up, hands off.
        v.Power.ChargeMJ = 0.02 * v.Power.CapacityMJ;
        v.Power.ShieldHp = 0.5 * v.Power.ShieldMaxHp;
        var outs = new Outages(v);
        for (int t = 0; t < 60 * 12 && !v.Controller.Frozen; t++)
        {
            yield return 0;
            outs.Tick();
        }
        outs.Judge("a bank run to nothing browns out, its generators running");
        v.SetSystem(StructureBar.Shields, false);
        v.Body.InParentVelocity = N.Vector3.Zero; // STAGING: its shield against a hover, not against braking a long fall
        int before = 0;
        for (int t = 0; t < 60 * 7; t++)
        {
            yield return 0;
            outs.Tick();
            if (t == 60 * 2) before = outs.Count; // (the outage it was switched off in, if any, is over)
        }
        Check(outs.Count == before && v.Powered, $"its shield switched off, it stays powered: {Gauge(v):F0}% after 7 s");
        Leave(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>A craft's brownouts, tick by tick: how long each lasted, what still ran in one, the charge each ended at and the height lost.</summary>
    sealed class Outages(Vessel v)
    {
        readonly List<int> _out = new(), _on = new();
        readonly float _from = v.Body.InParentPosition.Y;
        float _low = v.Body.InParentPosition.Y;
        double _ended = double.PositiveInfinity, _was, _shield;
        string _ran;
        int _run;
        bool _down;

        public int Count => _out.Count;

        public void Tick()
        {
            StructurePower p = v.Power;
            bool down = !v.Powered;
            if (down != _down)
            {
                (_down ? _out : _on).Add(_run);
                if (!down) _ended = Math.Min(_ended, _was / p.CapacityMJ); // (the charge it came back on, the tick before)
                (_down, _run) = (down, 0);
            }
            _run++;
            _was = p.ChargeMJ;
            _low = MathF.Min(_low, v.Body.InParentPosition.Y);
            if (down && _ran == null && (p.ShieldHp > 0 || v.GravityHolds || v.Flight.LiftPower > 0 || v.Flight.Power > 0)) _ran = $"shield {p.ShieldHp:F0}, gravity {v.GravityHolds}, thrusters {v.Flight.LiftPower:P0} and {v.Flight.Power:P0}";
            if (!down && _out.Count > 0) _shield = Math.Max(_shield, p.ShieldHp);
        }

        public void Judge(string what)
        {
            double Mid(List<int> l) => l.Count == 0 ? 0 : l.OrderBy(x => x).ElementAt(l.Count / 2) / 60.0;
            GD.Print($"    {v.Name}: {_out.Count} brownouts, out {Mid(_out):F2} s at a time ({(_out.Count > 0 ? _out.Min() / 60.0 : 0):F2} to {(_out.Count > 0 ? _out.Max() / 60.0 : 0):F2}), on {Mid(_on.Skip(1).ToList()):F2} s between; {_from - _low:F1} m lost");
            Check(_out.Count > 0 && _ran == null && _ended >= v.Power.Rules.BrownoutEnds - 1e-6 && _shield > 0,
                $"{what}: its thrusters, shield and gravity all cut ({_ran ?? "nothing ran"}), and come back on {_ended:P1} of its charge, the shield from nothing (to {_shield:F0})");
        }
    }

    /// <summary>Twenty traders and twenty scouts at gravities from 0.2 to 2.2 g: their power gear and the fuel packs they carry.</summary>
    void Fleet(GameData data)
    {
        GD.Print("-- a fleet of NPC craft --");
        var rng = Rolls.Of(nameof(Fleet));
        var pack = data.Items.Item("fuel-pack");
        foreach (CraftRole role in new[] { CraftRole.Trader, CraftRole.Scout })
        {
            var packs = new List<int>();
            string fault = null;
            for (int i = 0; i < 20; i++)
            {
                int seed = rng.Next();
                float g = (0.2f + 2f * (float)rng.NextDouble()) * 9.81f;
                Structure s = SmallCraft.Roll(data.Catalogue, role, CraftStyle.Freeholder, seed, g, out string why);
                if (s == null) { GD.Print($"    {role} {seed} at {g:F1}: {why}"); continue; }
                fault ??= StructureStats.Compute(s).PowerFault(CoreMode.Flight, g) is string f ? $"{role} {seed} at {g:F1} m/s²: {f}" : null;
                packs.Add((int)Math.Ceiling(CraftNeeds.Default.FuelMJ(StructureStats.Compute(s), g) / (pack.FuelUnits * data.Power.FuelUnitMJ)));
            }
            packs.Sort();
            Check(packs.Count == 20 && fault == null, $"{role}s at 0.2 to 2.2 g: {packs.Count} of 20 rolled, each with power for what it does ({fault ?? "none short"}); fuel packs {packs[0]} to {packs[^1]}, middle {packs[packs.Count / 2]}");
        }
    }
}
