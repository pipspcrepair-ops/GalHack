using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Arms;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Building = GalHack.Structures.Building;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>What becomes of a wreck that lies held where no ground is solid (--part=held): shot at, its ground dug, and somebody come up to it.</summary>
public partial class WreckFallTest
{
    /// <summary>How far a loose thing's lowest corner is over the land at or under it, m.</summary>
    float Gap(Vessel v) => v.ShapeCorners().Min(c => c.Y - Zone.Grounds.Top(c.X, c.Z, c.Y + 0.05f));

    IEnumerable<int> Held()
    {
        Vector3 pad = _play.FlatSpot(_game.Start, 300f, 1.1f, span: 14f, dry: 30f, taken: p => OnBuilt(p, 0f, new Vector3(-14.5f, 0f, -3.5f), new Vector3(14.5f, 0f, 3.5f)));
        foreach (int x in Off(pad, 110f)) yield return x;
        Playthrough.Clearing(Zone, pad, 40f);
        // Two heavy ends and a beam between them.
        var s = new Structure(Zone.Data.Catalogue) { Name = "Two Ends" };
        void Fill(int x0, int x1, int y0, int y1, int z0, int z1)
        {
            for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++) s.Set(new Int3(x, y, z), Building.Make(s, Zone.Data.Catalogue.Type("iron-plated")));
        }
        Fill(-14, -8, 0, 3, -3, 3);
        Fill(8, 14, 0, 3, -3, 3);
        Fill(-7, 7, 1, 1, 0, 0);
        Vessel v = Loose(s, pad + Vector3.Up * 4f, N.Quaternion.Identity);
        for (int t = 0; t < 60 * 20 && !Zone.Held.Contains(v.Body); t++) yield return 0;
        foreach (int x in _drive.Wait(120)) yield return x;
        if (!Zone.Held.Contains(v.Body)) throw new InvalidOperationException($"SET-UP MISS: the wreck is never held ({Gap(v):F2} m over the ground)");

        // A ship's rocket in one end of it, from the air over it.
        float cell = s.Grid.CellSize;
        WeaponDef rocket = Zone.Data.Mounts.Get("turret-rocket");
        N.Vector3 was = v.Body.WorldPosition;
        N.Quaternion stood = v.Body.WorldRotation;
        float harm = v.Body.Damage, went = 0f;
        int blocks = v.Structure.BlockCount, hits = _game.Arms.BlockHits, others = Zone.Vessels.Count;
        var before = Zone.Vessels.ToHashSet(); // (what the parts before this one left lying there is none of its own)
        void Fire(N.Vector3 at)
        {
            Vector3 aim = v.Body.WorldPoint(at).ToGodot(), from = aim + new Vector3(12f, 25f, 20f);
            WorldFire.Fire(_game, rocket, from, aim);
        }
        Fire(new N.Vector3(-11f, 2f, 0f) * cell);
        for (int t = 0; t < 240; t++) { yield return 0; went = MathF.Max(went, N.Vector3.Distance(v.Body.WorldPosition, was)); }
        GD.Print($"  (a rocket in one end of a held wreck: {_game.Arms.BlockHits - hits} hits, {blocks - v.Structure.BlockCount} of {blocks} blocks and {v.Body.Damage - harm:F1} hull points gone; it went {went * 1000f:F1} mm at the most, and lies {N.Vector3.Distance(v.Body.WorldPosition, was) * 1000f:F1} mm off)");
        if (_game.Arms.BlockHits == hits) throw new InvalidOperationException("SET-UP MISS: the rocket missed it");

        // And in its beam, till it is in two.
        int fired = 0;
        for (; fired < 12 && Zone.Vessels.Count == others; fired++)
        {
            Fire(new N.Vector3(fired % 3 - 1f, 1f, 0f) * cell);
            foreach (int x in _drive.Wait(90)) yield return x;
        }
        foreach (int x in _drive.Wait(600)) yield return x;
        List<Vessel> parts = Zone.Vessels.Where(q => q == v || !before.Contains(q) && q.Body.Motion == GalHack.Physics.Motion.Free && q.Body.WorldPosition.ToGodot().DistanceTo(pad) < 30f && q.Structure.Count > 20).ToList();
        string Told(Vessel p) => $"{p.Structure.BlockCount} blocks, {p.Body.Damage:F1} hull points down, {Gap(p):F2} m over the land{(Zone.Held.Contains(p.Body) ? ", held" : "")}{(p.Body.Asleep ? "" : ", AWAKE")}";
        GD.Print($"  ({fired} rockets in its beam: {parts.Count} parts: {string.Join("; ", parts.Select(Told))})");
        Check(parts.Count == 2 && parts.All(p => Zone.Held.Contains(p.Body) && MathF.Abs(Gap(p)) < 0.1f),
            $"a wreck held where no ground is solid is cut in two by rockets as any is, and both parts lie on the land ({fired} rockets; {string.Join("; ", parts.Select(Told))})");

        if (parts.Count != 2) yield break;

        // The ground blown out from under one of them.
        Vessel low = parts[1];
        Vector3 mid = low.Body.WorldCenterOfMass.ToGodot();
        float from = low.Body.WorldPosition.Y;
        var land = new List<N.Vector3>();
        for (int x = -2; x <= 2; x++) for (int z = -2; z <= 2; z++) land.Add(new N.Vector3(mid.X + 2.5f * x, Zone.Grounds.Top(mid.X + 2.5f * x, mid.Z + 2.5f * z), mid.Z + 2.5f * z));
        foreach (N.Vector3 p in land) Zone.Edits.Blast(p, 3.5f);
        float air = Gap(low);
        foreach (int x in _drive.Wait(420)) yield return x;
        GD.Print($"  (the ground blown {air:F1} m from under one: 7 s on {from - low.Body.WorldPosition.Y:F1} m down, {Told(low)})");
        if (air < 1f) throw new InvalidOperationException($"SET-UP MISS: the ground went only {air:F2} m from under it");
        Check(MathF.Abs(Gap(low)) < 0.1f && Zone.Held.Contains(low.Body), $"the ground blown out from under a held wreck with nobody near, it comes down onto what is left ({air:F1} m of air under it; 7 s on {from - low.Body.WorldPosition.Y:F1} m down, {Told(low)})");

        // Somebody comes up to them: let go, they lie where they lay, or roll off the one corner they were held on.
        var lay = parts.Select(p => (p.Body.WorldPosition, p.Body.Damage)).ToList();
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(pad.X, pad.Z + 28f) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled(30)) yield return x;
        for (int t = 0; t < 1800 && parts.Any(p => Zone.Held.Contains(p.Body)); t++) yield return 0;
        foreach (int x in _drive.Wait(600)) yield return x;
        string after = string.Join("; ", parts.Select((p, i) => $"{N.Vector3.Distance(p.Body.WorldPosition, lay[i].WorldPosition):F2} m from where it lay, {p.Body.Damage - lay[i].Damage:F1} hull points more, {(p.Body.Asleep ? "asleep" : "AWAKE")}{(p.Binding is GalHack.Physics.Engine.FreeBinding { Rigid.Freeze: true } ? ", FIXED" : "")}"));
        GD.Print($"  (somebody come, the ground solid: {after})");
        Check(parts.All(p => !Zone.Held.Contains(p.Body) && p.Body.Asleep && p.Binding is GalHack.Physics.Engine.FreeBinding { Rigid.Freeze: false }) && parts.Select((p, i) => N.Vector3.Distance(p.Body.WorldPosition, lay[i].WorldPosition)).All(d => d < 2f) && parts.Select((p, i) => p.Body.Damage - lay[i].Damage).All(d => d < 1f),
            $"once its ground is solid a held wreck is let go, and lies where it lay, unharmed ({after})");
        foreach (Vessel p in parts) Zone.Remove(p);
        yield return 0;
    }
}
