using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Items.Bridge;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Vessels;
using Structure = GalHack.Structures.Structure;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A structure whose blocks change without a pause (one being shot at, or built on) goes on showing its state (T7.40, found by the live displays): a block of a base's
/// wall goes or comes back every tick, while its bank and its shield are set to one share after another and its power is switched off and on. On a fresh random world.
///
/// Run: G:\GalHack\.tools\queue\test-q.ps1 -Project prototypes/slice -Scene res://tests/EditedTest.tscn
/// </summary>
public partial class EditedTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    /// <summary>A block of a structure gone and back, a tick each, for so many ticks (an even number leaves it as it was).</summary>
    public static IEnumerable<int> Editing(Vessel v, Int3 cell, Block whole, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            if (i % 2 == 0) v.Structure.Clear(cell); else v.Structure.Set(cell, whole);
            v.ApplyEdits();
            yield return 0;
        }
    }

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        var play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        FieldRig rig = FieldRig.Build(_game, play.FlatSpot(_game.Start, 30f, span: 12f));
        Vessel v = rig.Room;
        Structure s = v.Structure;
        var (at, shieldBlock) = LivingTest.At(s, s.Catalogue.Type("shield-t1"), new Int3(2, 6, 2), LivingTest.Facing(Dir.NegZ));
        if (Building.Place(s, at, shieldBlock, GalHack.Claims.Claim.Sleepers) is var why and not PlaceError.None) throw new InvalidOperationException($"SET-UP MISS: a shield won't stand on its roof: {why}");
        v.ApplyEdits();
        _game.Survivor.PlaceAboard(v, rig.Local(4f, 0.55f, 1.6f));
        foreach (int x in _drive.Wait(90)) yield return x;
        StructurePower p = v.Power;
        if (!v.View.Powered || p.ShieldMaxHp <= 0) throw new InvalidOperationException("SET-UP MISS: no power, or no shield");

        Int3 cell = new(0, 3, 3);
        Block whole = s.Get(cell);
        var off = new List<string>();
        foreach (float share in new[] { 0.3f, 0.8f, 0.5f, 0.9f, 0.4f, 0.7f })
        {
            (p.ChargeMJ, p.ShieldHp) = (p.CapacityMJ * share, p.ShieldMaxHp * share);
            foreach (int x in Editing(v, cell, whole, 30)) yield return x;
            Readouts r = v.View.Readouts;
            double charge = p.ChargeMJ / p.CapacityMJ, shield = p.ShieldHp / p.ShieldMaxHp;
            if (Math.Abs(r.Charge - charge) > 0.03 || Math.Abs(r.Shield - shield) > 0.06) off.Add($"set to {share:P0}: the bank's bar {r.Charge:P0}, it is {charge:P0}; the shield's {r.Shield:P0}, it is {shield:P0}");
            foreach (int x in Editing(v, cell, whole, 30)) yield return x;
        }
        Check(off.Count == 0, $"its blocks changing every tick, the bars of its bank and its shield follow them: {string.Join("; ", off.DefaultIfEmpty("all"))}");
        v.PowerOn = false;
        foreach (int x in Editing(v, cell, whole, 30)) yield return x;
        bool dark = !v.View.Powered;
        v.PowerOn = true;
        foreach (int x in Editing(v, cell, whole, 30)) yield return x;
        Check(dark && v.View.Powered, $"its blocks changing every tick, its power off shows, and on again (dark {dark}, lit again {v.View.Powered})");
    }
}
