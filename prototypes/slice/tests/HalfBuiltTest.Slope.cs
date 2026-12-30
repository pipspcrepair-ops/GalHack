using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using Slice.Construction;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

public partial class BlueprintCargoTest
{
    /// <summary>Ground of 10 to 15 degrees, even enough for a craft this wide to be stood on.</summary>
    Vector3 Slope(float span)
    {
        for (int i = 0; i < 20000; i++)
        {
            float a = Rolled.NextSingle() * MathF.Tau, d = 60f + Rolled.NextSingle() * (i < 8000 ? 1500f : 6000f);
            Vector3 at = Zone.Grounds.NaturalAt(_game.Start.X + MathF.Cos(a) * d, _game.Start.Z + MathF.Sin(a) * d);
            if (Zone.Water != null && Zone.Water.LiquidAt(at.X, at.Z, out _) || Play.RuinAt(at, 80f)) continue;
            float Y(float x, float z) => Zone.Grounds.NaturalAt(at.X + x, at.Z + z).Y - at.Y;
            float dx = (Y(span, 0f) - Y(-span, 0f)) / (2f * span), dz = (Y(0f, span) - Y(0f, -span)) / (2f * span), lean = Mathf.RadToDeg(MathF.Atan(MathF.Sqrt(dx * dx + dz * dz)));
            if (lean is < 10f or > 15f) continue;
            float off = 0f;
            for (int x = -3; x <= 3; x++) for (int z = -3; z <= 3; z++) off = MathF.Max(off, MathF.Abs(Y(x * span / 3f, z * span / 3f) - (dx * x + dz * z) * span / 3f));
            if (off > 0.4f) continue;
            GD.Print($"  (a slope of {lean:F1} degrees at {at:F0}, even to {off:F2} m over {span * 2f:F0} m)");
            return at;
        }
        throw new InvalidOperationException($"SET-UP MISS: no even slope of 10 to 15 degrees on {World}");
    }

    /// <summary>How far it is over the height the game would stand it at, as it is turned now, m; less than 0: it sits too low, on legs drawn in or on a hull in the ground.</summary>
    float Off(Vessel v)
    {
        Vector3 at = v.Body.WorldPosition.ToGodot();
        var stands = new Standing(v.Structure, v.Spec?.Legs, Zone.Data.Rules.Build.CraftGap);
        return at.Y - stands.Height(Underfoot.Under(Zone, at, at.X, at.Z, stands.Reach, stands.Pad), new Basis(v.Body.WorldRotation.ToGodot()), at.X, at.Z);
    }

    /// <summary>The way up the slope it is on, level.</summary>
    Vector3 Uphill(Vessel v)
    {
        Vector3 at = v.Body.WorldPosition.ToGodot();
        float Y(float x, float z) => Zone.Grounds.NaturalAt(at.X + x, at.Z + z).Y;
        return new Vector3(Y(4f, 0f) - Y(-4f, 0f), 0f, Y(0f, 4f) - Y(0f, -4f)).Normalized();
    }

    /// <summary>A picture of its feet from across the slope, by day.</summary>
    IEnumerable<int> Shot(Vessel v, string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        GetWindow().Size = new Vector2I(1400, 788);
        Vector3 at = v.Body.WorldPosition.ToGodot(), across = Uphill(v).Cross(Vector3.Up), eye = Zone.Grounds.NaturalAt(at.X + across.X * 13f, at.Z + across.Z * 13f) + Vector3.Up * 1.6f;
        foreach (int x in Harness.Noon(Zone, at)) yield return x;
        _game.FixedCamera = new Transform3D(Basis.LookingAt(Zone.Grounds.NaturalAt(at.X, at.Z) + Vector3.Up * 0.8f - eye), eye);
        foreach (int x in Ticks(90)) yield return x;
        GD.Print($"  (picture: {GetViewport().GetTexture().GetImage().SavePng(file)}, {file})");
        _game.FixedCamera = null;
    }

    /// <summary>Lying on its side as the weather might have thrown it, a block off it doesn't stand it up.</summary>
    void Lying(Vessel v)
    {
        N.Vector3 at = v.Body.InParentPosition;
        N.Quaternion turned = v.Body.InParentRotation, lies = N.Quaternion.Normalize(turned * N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitZ, 1f));
        v.Body.InParentPosition = at + new N.Vector3(0f, 2f, 0f);
        v.Body.InParentRotation = lies;
        Structure s = v.Structure;
        Tool.Remove(v, s.Blocks().Select(b => b.pos).Where(p => p != s.Core).OrderByDescending(p => p.Y).ThenByDescending(p => p.X).ThenByDescending(p => p.Z).First());
        float lean = Mathf.RadToDeg((new Basis(v.Body.InParentRotation.ToGodot()) * Vector3.Up).AngleTo(new Basis(lies.ToGodot()) * Vector3.Up));
        Check(lean < 0.1f && MathF.Abs(v.Body.InParentPosition.Y - at.Y - 2f) < 0.01f, $"half built and thrown on its side, a block off it doesn't stand it up ({lean:F1} degrees and {(v.Body.InParentPosition.Y - at.Y - 2f) * 1000f:F0} mm moved)");
        v.Controller.PlaceLanded(v.Body, at, MathX.Heading(turned));
        v.Body.InParentRotation = turned;
        v.Binding.Teleport();
    }

    /// <summary>One of the game's own craft on legs and the test's own, on its hull, each built half on a slope, put down there, woken (one of them shoved aside with it), and gone on with: none slides, turns or is let go of, and each stands on the ground when whole.</summary>
    IEnumerable<int> OnASlope()
    {
        Empty();
        _game.Progress.AllOpen = true;
        Bill Needs(LibraryEntry e) { Bill b = Hull(Items, e.Plan).Clone(); foreach (string id in b.Ids.ToList()) b.Add(id, 2); return b; }
        var legged = Tab.Library.Starters.Where(e => e.Plan.Blocks().Any(b => e.Plan.TypeOf(b.block).Id.StartsWith("gear-")) && Items.VolumeOf(Needs(e)) <= Bag.FreeSu).ToList();
        if (legged.Count == 0) throw new InvalidOperationException("SET-UP MISS: a bag pays for no craft on legs");
        foreach (string kind in new[] { "legs", "hull", "shoved" })
        {
            LibraryEntry e = kind == "hull" ? Halfway("Slope") : Pick(legged);
            bool shoved = kind == "shoved";
            Empty();
            Add(Needs(e));
            foreach (int x in Start(e, false, Slope(MathF.Max(e.Size.X, e.Size.Z) * 0.5f + 2f))) yield return x;
            Vessel v = Tool.Underway;
            var wrong = new List<string>();
            float most = 0f, turned = 0f, tipped = 0f, up = 0f, freed = 0f;
            (Vector3 At, float Heading, Basis Turn) was = default;
            void Mark() => was = (v.Body.WorldPosition.ToGodot(), MathX.Heading(v.Body.WorldRotation), new Basis(v.Body.WorldRotation.ToGodot()));
            void Look()
            {
                Vector3 now = v.Body.WorldPosition.ToGodot(), moved = now - was.At;
                most = MathF.Max(most, new Vector2(moved.X, moved.Z).Length());
                up = MathF.Max(up, MathF.Abs(moved.Y));
                turned = MathF.Max(turned, Mathf.RadToDeg(MathF.Abs(MathX.WrapAngle(MathX.Heading(v.Body.WorldRotation) - was.Heading))));
                tipped = MathF.Max(tipped, Mathf.RadToDeg((new Basis(v.Body.WorldRotation.ToGodot()) * Vector3.Up).AngleTo(was.Turn * Vector3.Up)));
                if (v.Controller is not { Frozen: true }) freed++;
            }
            string Said(string when)
            {
                string s = $"{when}: {most * 1000f:F1} mm aside, {up * 1000f:F0} mm up or down, turned {turned:F2} and tipped {tipped:F2} degrees, let go of for {freed:F0} ticks, {Mathf.RadToDeg((new Basis(v.Body.WorldRotation.ToGodot()) * Vector3.Up).AngleTo(Vector3.Up)):F1} degrees off level, {(v.StandsAsBuilt ? "stands as built" : "NOT AS BUILT")}, {v.Structure.Count} of {e.Plan.Count} blocks";
                GD.Print($"  ({e.Name}, {s})");
                if ((most > 0.001f || turned > 0.05f) && !(shoved && when == "woken")) wrong.Add(s);
                (most, turned, tipped, up, freed) = (0f, 0f, 0f, 0f, 0f);
                return s;
            }
            Mark();
            foreach (int x in On(() => { Look(); return v.Structure.Count >= e.Plan.Count / 2; })) yield return x;
            Said("built half");
            foreach (int x in PutDown()) yield return x;
            Mark();
            for (int t = 0; t < 240; t++) { Look(); yield return 0; }
            string held = Said("put down");
            if (!legged.Contains(e)) Lying(v);
            v.Controller.Wake(v.Body);
            if (shoved) v.Body.InParentVelocity = (Uphill(v) * 3f + Vector3.Up * 2f).ToNumerics(); // (uphill, for now: off its legs it slides on and on down a slope, T4.8's row "A craft off its legs and moving on a slope slides on and on". Shove it downhill once that is mended.)
            bool moving = false, awake = false;
            for (int t = 0; t < 300; t++)
            {
                Look();
                if (t == 2) moving = v.StandsAsBuilt;
                if (t == 20) awake = v.StandsAsBuilt || v.Controller is { Frozen: true };
                yield return 0;
            }
            if (shoved && moving) wrong.Add("still flying aside, it counts as standing");
            if (!shoved && !awake) wrong.Add("come down onto its feet and still awake, it doesn't count as standing");
            if (!v.StandsAsBuilt) wrong.Add("woken, it no longer stands as built");
            float aside = most;
            Said("woken");
            if (shoved && (aside < 0.05f || v.Controller is not { Frozen: true })) throw new InvalidOperationException($"SET-UP MISS: shoved, it went {aside:F2} m aside and {(v.Controller.Frozen ? "came to rest" : "slides on")}");
            foreach (int x in GoOn(v)) yield return x;
            Mark();
            foreach (int x in On(() => { Look(); return false; })) yield return x;
            Said("gone on with");
            bool whole = v.Structure.Count >= e.Plan.Count;
            for (int t = 0; t < 300; t++) { Look(); yield return 0; }
            Said("done");
            float off = Off(v);
            if (DisplayServer.GetName() != "headless" && Arg("shots") is { } dir) foreach (int x in Shot(v, Path.Combine(dir, $"{kind}.png"))) yield return x;
            if (MathF.Abs(off) > 0.02f) wrong.Add($"whole, it is {off * 1000f:F0} mm over where it would stand");
            Check(wrong.Count == 0 && whole, $"half built on a slope of 10 to 15 degrees, put down, woken and gone on with to its last block, a craft {(shoved ? "on legs, shoved aside while half built," : legged.Contains(e) ? "on legs" : "on its hull")} neither slides along the ground nor turns, and stands on the ground whole ({e.Name}: {(whole ? held : $"NOT WHOLE: {v.Structure.Count} of {e.Plan.Count}, \"{Tool.Verdict}\"")}{(wrong.Count == 0 ? "" : $"; {string.Join("; ", wrong)}")})");
            if (Tool.Projecting) Tool.StopProjecting();
            Empty();
            Zone.Remove(v);
            foreach (int x in Ticks(5)) yield return x;
        }
    }
}
