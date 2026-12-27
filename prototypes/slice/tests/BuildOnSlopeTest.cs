using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A craft built from its blueprint on a slope stands on the ground as it grows (Vessel.Settle; PLANNING, 22 Dec): the projector set going on
/// a real slope, the button held till the craft is whole. It never drops, no block of it is left in the ground, and it ends where its blueprint
/// was shown. On flat ground a craft that hangs and falls comes down in its own place, so only a slope tells. Two craft: the Skiff, and a cross
/// of plates whose four legs hang under the tips of its arms, the last blocks on: they lift it whole, one after the other.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/BuildOnSlopeTest.tscn [-Extra '--seed=N','--type=K'] [-Window]
/// </summary>
public partial class BuildOnSlopeTest : FocusScene
{
    protected override double WatchdogMinutes => 20; // (six worlds of eight pads, on a busy machine)

    /// <summary>How steep the ground is under a pad, degrees, how far from an even slope any of it lies, m, and how far from the start one is looked for, m.</summary>
    const float Least = 6f, Most = 14f, Even = 0.35f, Within = 320f;

    /// <summary>The cross: a core, four arms three plates long, and a leg under each tip.</summary>
    const string Cross = "schema galhack.blueprint\nversion 1\nname \"Cross\"\ngrid 1m\nmode flight\ngravity on\nblock 0 0 0 core\n"
        + "block -3..-1 0 0 base-block\nblock 1..3 0 0 base-block\nblock 0 0 -3..-1 base-block\nblock 0 0 1..3 base-block\n"
        + "block -3 -1 0 gear-standard\nblock 3 -1 0 gear-standard\nblock 0 -1 -3 gear-standard\nblock 0 -1 3 gear-standard\n";

    Game.Game _game;

    /// <summary>Plants stood round every pad a craft could have had: the world lacks a clear one.</summary>
    bool _wooded;

    SurfaceZone Zone => _game.Zone;

    protected override IEnumerable<int> Scenario()
    {
        var wanted = new Wanted($"two clear, dry pads on a slope of {Least:F0} to {Most:F0} degrees within {Within:F0} m of the start", tries: 6);
        foreach (WorldChoice world in World.Rerolls().Take(2).Concat(World.EveryKind()))
        {
            if (!wanted.Again) yield break;
            World = world;
            foreach (int x in Begin()) yield return x;
            _game = Play.Game;
            Quiet(_game);
            Harness.Spare(_game, "BuildOnSlopeTest's subject is the craft and the ground, never the builder's body");
            List<(Vector3 Pad, Vector3 Along, float Steep)> pads = Slopes();
            _wooded = pads.Count < 2;
            if (!_wooded)
            {
                foreach (int x in Play.MakeTool()) yield return x;
                _game.Progress.AllOpen = true;
                Structure cross = Blueprint.Load(Cross, Zone.Data.Catalogue, out var errors);
                if (cross == null || errors.Count > 0) throw new InvalidOperationException($"SET-UP MISS: the cross doesn't load: {string.Join("; ", errors)}");
                foreach (int x in Grow(_game.StarterPlan, pads, lastOn: 0)) yield return x;
                if (!_wooded) foreach (int x in Grow(cross, pads, lastOn: 4)) yield return x;
            }
            if (_wooded) wanted.Lacked($"{world}");
            else wanted.Have();
            _game.QueueFree();
            yield return 0;
        }
    }

    /// <summary>
    /// A blueprint projected on the next pad that takes it and built whole; <see cref="_wooded"/> when plants stand round them all (their solids are there only near
    /// somebody, so each is looked at from beside it). A pad the tool itself turns down is a miss. <paramref name="lastOn"/>: how many legs go on after all the rest (0: not asked).
    /// </summary>
    IEnumerable<int> Grow(Structure plan, List<(Vector3 Pad, Vector3 Along, float Steep)> pads, int lastOn)
    {
        foreach (var (item, n) in _game.Builder.TotalCost(plan)) _game.Pack.Add(item, n);
        Vector3 shown = default; // where the blueprint stood as you clicked
        void Down(Vessel v) => shown = v.Body.InParentPosition.ToGodot();
        _game.Builder.Started += Down;
        Vessel craft = null;
        float steep = 0f;
        bool refused = false;
        while (craft == null && pads.Count > 0)
        {
            var (pad, along, slope) = pads[0];
            pads.RemoveAt(0);
            steep = slope;
            _game.Builder.Project(plan);
            foreach (int x in StandAt(_game, pad + along * 7f)) yield return x;
            var room = new BoxShape3D { Size = new Vector3(14f, 10f, 14f) };
            if (Zone.Query.Touches(room, new Transform3D(Basis.Identity, pad + Vector3.Up * 5.5f), Mask.Trees)) { GD.Print($"  (plants stand round the pad at {pad}: the next)"); continue; }
            for (int i = 0; i < 300 && !_game.Builder.PlanShown; i++)
                foreach (int x in Play.Drive.LookAt(pad, 1)) yield return x;
            foreach (int x in Play.Drive.LookAt(pad, 6)) yield return x;
            foreach (int x in Play.Drive.Click()) yield return x;
            craft = _game.Builder.Underway;
            if (craft == null) GD.Print($"  (nothing set down at {pad}: {_game.Builder.Verdict})");
            refused |= craft == null;
        }
        _game.Builder.Started -= Down;
        if (craft == null && !refused)
        {
            _wooded = true;
            yield break;
        }
        if (craft == null) throw new InvalidOperationException($"SET-UP MISS: no pad on a slope took the {plan.Name}");
        // Set down, it builds from anywhere: you stand well clear of all of it.
        Vector3 away = (_game.Survivor.WorldFeet - craft.Body.InParentPosition.ToGodot()) with { Y = 0f };
        foreach (int x in StandAt(_game, craft.Body.InParentPosition.ToGodot() + away.Normalized() * 13f)) yield return x;
        if (_game.Pack.Selected != 3) foreach (int x in Play.Drive.Tap(Key.Key4)) yield return x;

        int legs = plan.Blocks().Count(b => IsLeg(plan, b.block)), early = 0, deep = 0, still = 0;
        float fell = 0f;
        while (_game.Builder.Underway == craft && still < 240)
        {
            int before = craft.Structure.Count;
            Play.Drive.Face(craft.Body.InParentPosition.ToGodot());
            _game.Controls.Primary = true;
            yield return 0;
            still = craft.Structure.Count > before ? 0 : still + 1;
            fell = MathF.Max(fell, craft.Body.InParentVelocity.Length());
            if (craft.Structure.BlockCount <= plan.BlockCount - legs) early = craft.Structure.Blocks().Count(b => IsLeg(craft.Structure, b.block));
            deep = Math.Max(deep, craft.Structure.Cells().Count(c => Zone.Grounds.Solid(craft.ToWorld(StructureBridge.CellCenter(craft.Structure, c.pos)))));
        }
        _game.Controls.Primary = false;
        foreach (int x in Play.Drive.Wait(60)) yield return x;
        if (craft.Structure.Count != plan.Count) throw new InvalidOperationException($"SET-UP MISS: the projector built {craft.Structure.Count} of the {plan.Name}'s {plan.Count} blocks ('{_game.Builder.Verdict}')");
        if (lastOn > 0 && (legs != lastOn || early > 0)) throw new InvalidOperationException($"SET-UP MISS: the {plan.Name}'s {legs} legs aren't the last blocks on ({early} went on before)");
        Vector3 off = craft.Body.InParentPosition.ToGodot() - shown;
        string which = lastOn > 0 ? $"the {plan.Name}, its {legs} legs the last blocks on" : $"the {plan.Name}";
        Check(fell < 0.1f, $"built on a slope it stands on the ground as it grows and never drops: {which}, on {steep:F0} degrees, at most {fell:F1} m/s");
        Check(deep == 0, $"built on a slope no block of it is ever left in the ground: {which}, {deep} at worst");
        Check(new Vector2(off.X, off.Z).Length() < 0.3f && MathF.Abs(off.Y) < 0.3f, $"built on a slope it ends where its blueprint was shown: {which}, {new Vector2(off.X, off.Z).Length():F2} m aside, {off.Y:F2} m up");
    }

    static bool IsLeg(Structure s, Block b) => s.TypeOf(b).Id.StartsWith("gear-", StringComparison.Ordinal);

    /// <summary>Pads on an even slope, nearest first and thirty metres apart, each with the way along its contour: dry, whole ground, clear of places and craft.</summary>
    List<(Vector3 Pad, Vector3 Along, float Steep)> Slopes()
    {
        var found = new List<(Vector3 Pad, Vector3 Along, float Steep)>();
        Vector3 start = _game.Start;
        float High(Vector3 p) => Zone.Grounds.Natural(p.X, p.Z);
        for (float r = 30f; r <= Within && found.Count < 8; r += 8f)
            for (float a = 0f; a < MathF.Tau && found.Count < 8; a += 8f / r)
            {
                Vector3 pad = start + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * r;
                pad.Y = High(pad);
                if (found.Any(f => f.Pad.DistanceTo(pad) < 30f) || pad.Y <= 1f || Zone.Water != null && Zone.Water.LiquidAt(pad.X, pad.Z, out _)) continue;
                var up = new Vector2(High(pad + Vector3.Right * 5f) - High(pad + Vector3.Left * 5f), High(pad + Vector3.Back * 5f) - High(pad + Vector3.Forward * 5f)) / 10f;
                float steep = Mathf.RadToDeg(MathF.Atan(up.Length()));
                if (steep < Least || steep > Most) continue;
                bool even = true;
                for (int k = 0; k < 16 && even; k++)
                {
                    var o = new Vector2(MathF.Cos(k * MathF.Tau / 8f), MathF.Sin(k * MathF.Tau / 8f)) * (k < 8 ? 3f : 7f);
                    even = MathF.Abs(High(pad + new Vector3(o.X, 0f, o.Y)) - pad.Y - up.Dot(o)) < Even;
                }
                if (!even || Zone.Vessels.Any(v => v.Body.InParentPosition.ToGodot().DistanceTo(pad) < 25f) || Zone.Devices.Any(d => d.GlobalPosition.DistanceTo(pad) < 12f)
                    || Play.RuinAt(pad, 10f) || Play.Hollowed(pad, 8f)) continue;
                Vector2 contour = new Vector2(-up.Y, up.X).Normalized();
                found.Add((pad, new Vector3(contour.X, 0f, contour.Y), steep));
            }
        return found;
    }
}
