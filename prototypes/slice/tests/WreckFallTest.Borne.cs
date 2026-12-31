using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Building = GalHack.Structures.Building;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The Skiff on something loose that lies on the ground, far lighter than it (--part=borne): let down gently on a stack of crates it lies there unhurt and landed, and comes down when they are taken away; let
/// fall on wreckage it is hurt once, as the ground would hurt it, and lies on that.
/// </summary>
public partial class WreckFallTest
{
    IEnumerable<int> Borne()
    {
        Vector3 pad = _play.FlatSpot(_game.Start, 130f, 2.6f, span: 16f, dry: 30f);
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(pad.X, pad.Z + 16f) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled(30)) yield return x;
        for (int t = 0; t < 1800 && !Zone.Streamer.CollidesAt(pad); t++) yield return 0;
        Playthrough.Clearing(Zone, pad, 30f);
        Structure plan = TestRows.Ours(Blueprint.Load(File.ReadAllText(GameData.Own("data/blueprints/starter.gbp")), Zone.Data.Catalogue, out _));
        Vessel v = Vessel.Spawn(Zone, plan, (Zone.Grounds.NaturalAt(pad.X + 14f, pad.Z) + Vector3.Up * 2.5f).ToNumerics(), 0f, landed: true);
        for (int t = 0; t < 600 && v.PendingShapes > 0; t++) yield return 0;
        v.Power.ChargeMJ = 0; // STAGING: no fuel and no charge, so its engines hold nothing up
        LandingGear gear = v.Controller.Gear;
        float cell = plan.Grid.CellSize, legs = Enumerable.Range(0, gear.Count).Max(i => gear.Leg(i).Length - gear.Leg(i).Hip.Y), belly = v.Body.WorldPosition.Y - v.ShapeCorners().Min(c => c.Y);
        var (lo, hi) = plan.Bounds();
        var middle = new N.Vector3((lo.X + hi.X + 1) * 0.5f * cell, 0f, (lo.Z + hi.Z + 1) * 0.5f * cell);
        int tall = Math.Max(2, (int)MathF.Ceiling((legs - belly) / cell) + 1); // (its feet hang clear of the ground)
        Vessel Pile(string name, int wide, Func<Int3, string> made)
        {
            var s = new Structure(Zone.Data.Catalogue) { Name = name };
            for (int x = -wide; x <= wide; x++)
                for (int y = 0; y < tall; y++)
                    for (int z = -wide; z <= wide; z++)
                        if (made(new Int3(x, y, z)) is { } type) s.Set(new Int3(x, y, z), Building.Make(s, Zone.Data.Catalogue.Type(type)));
            s.DirtyChunks.Clear();
            return Loose(s, Zone.Grounds.NaturalAt(pad.X, pad.Z) + Vector3.Up * 0.3f, N.Quaternion.Identity);
        }
        // Over the pile's middle, its belly so far over it.
        float Over(Vessel pile, float up)
        {
            Vector3[] corners = pile.ShapeCorners().ToArray();
            float top = corners.Max(c => c.Y);
            var at = new N.Vector3(corners.Average(c => c.X), top + belly + up, corners.Average(c => c.Z));
            v.Controller.Place(v.Body, at - middle, 0f);
            v.Binding.Teleport();
            return top;
        }
        int harmful = 0;
        float harm = 0f, met = 0f;
        Body hit = null; // (what the hardest blow was on)
        void Struck(ImpactInfo i)
        {
            if (i.Body != v.Body && i.Other != v.Body) return;
            if (i.Speed > met) (met, hit) = (i.Speed, i.Body == v.Body ? i.Other : i.Body);
            if (i.Damage <= 0f) return;
            harmful++;
            harm += i.Damage;
            if (harmful < 8) GD.Print($"    blow {harmful}: {i.Speed:F1} m/s on {(i.Body == v.Body ? i.Other : i.Body)?.Label ?? i.Surface.ToString()}, {i.Damage:F2} harm");
        }
        string Lying(float top) => $"{(v.Controller.Frozen ? "landed" : "not landed")}, reading {v.Body.InParentVelocity.Length():F1} m/s, its belly {v.Body.WorldPosition.Y - belly - top:F2} m over it, a foot on something {gear.Attached}";

        Vessel crates = Pile("Crates", 1, _ => "container-t1");
        for (int t = 0; t < 900 && !crates.Body.Asleep; t++) yield return 0;
        float mass = crates.Body.Mass, whole = v.Body.Damage;
        int blocks = v.Structure.Count;
        Zone.Physics.Impact += Struck;
        float on = Over(crates, 0.25f);
        int took = 0;
        for (; took < 600 && !v.Controller.Frozen; took++) yield return 0;
        foreach (int x in _drive.Wait(60)) yield return x;
        if (gear.Attached || MathF.Abs(v.Body.WorldPosition.Y - belly - on) > 0.4f) throw new InvalidOperationException($"SET-UP MISS: the Skiff isn't on the crates ({Lying(on)})");
        Check(v.Controller.Frozen && harm == 0f && v.Body.Damage == whole && v.Structure.Count == blocks,
            $"a Skiff let down on loose crates that lie on the ground lies on them unhurt and is landed ({v.Body.Mass / 1000f:F0} t on {mass / 1000f:F1} t, {tall} high; after {took} ticks {Lying(on)}; {harm:F2} harm)");
        foreach (int x in Pictured(v, pad, "borne-crates", off: new Vector3(10f, 3f, 13f))) yield return x;
        float was = v.Body.WorldPosition.Y;
        Zone.Remove(crates);
        for (int t = 0; t < 600 && (t < 60 || !v.Controller.Frozen); t++) yield return 0;
        Check(v.Controller.Frozen && was - v.Body.WorldPosition.Y > 0.5f, $"and comes down onto the ground when they are taken away ({was - v.Body.WorldPosition.Y:F2} m lower, landed {v.Controller.Frozen}, on its feet {gear.Attached})");

        // (out of the way first: wreckage put where it stands is pushed out from under it)
        v.Controller.Place(v.Body, (Zone.Grounds.NaturalAt(pad.X + 14f, pad.Z) + Vector3.Up * 2.5f).ToNumerics(), 0f);
        v.Binding.Teleport();
        for (int t = 0; t < 600 && (t < 60 || !v.Controller.Frozen); t++) yield return 0;
        Random rng = Rolls.Of("what is left of the wreckage");
        Vessel wreckage = Pile("Wreckage", 2, c => c.Y == tall - 1 && (Math.Abs(c.X) == 2 || Math.Abs(c.Z) == 2) && rng.NextSingle() < 0.6f ? null : "iron-plated");
        for (int t = 0; t < 900 && !wreckage.Body.Asleep; t++) yield return 0;
        mass = wreckage.Body.Mass;
        (harmful, harm, met, hit) = (0, 0f, 0f, null);
        on = Over(wreckage, 8f);
        for (took = 0; took < 900 && !v.Controller.Frozen; took++) yield return 0;
        foreach (int x in _drive.Wait(60)) yield return x;
        Zone.Physics.Impact -= Struck;
        if (hit != wreckage.Body) throw new InvalidOperationException($"SET-UP MISS: the Skiff didn't come down on the wreckage but on {hit?.Label ?? "the ground"} ({Lying(on)})");
        float worth = Impacts.Damage(v.Body.Mass, met, Zone.Physics.Rules.Contacts, BodyKind.Vessel);
        if (worth <= 0f) throw new InvalidOperationException($"SET-UP MISS: the Skiff came down on the wreckage at {met:F1} m/s, too slow to be hurt");
        Check(v.Controller.Frozen && harmful == 1 && MathF.Abs(harm - worth) < 0.1f * worth,
            $"one that falls 8 m on wreckage is hurt once, as the ground would hurt it, and lies landed ({v.Body.Mass / 1000f:F0} t on {mass / 1000f:F1} t at {met:F1} m/s: {harm:F2} harm in {harmful} blows, the ground {worth:F2}; after {took} ticks {Lying(on)})");
        foreach (int x in Pictured(v, pad, "borne-wreckage", off: new Vector3(10f, 3f, 13f))) yield return x;
        Zone.Remove(wreckage);
        Zone.Remove(v);
    }
}
