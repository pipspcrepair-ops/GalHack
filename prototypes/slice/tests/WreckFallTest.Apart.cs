using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Deco;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Places;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Building = GalHack.Structures.Building;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>What a blow breaks off a hull goes a few pieces a tick (<see cref="Vessel.PartedATick"/>): none is ever out of sight, none loses the way it went, none goes through what it lies on, and nothing is lost (--part=apart).</summary>
public partial class WreckFallTest
{
    /// <summary>Told once a frame, after everything in it has been drawn again.</summary>
    Action _framed;

    public override void _Process(double delta) => _framed?.Invoke();

    /// <summary>How many towers stand on the comb, and how far apart.</summary>
    const int Towers = 8, Every = 5;

    /// <summary>The spine's length, blocks.</summary>
    const int Long = Towers * Every;

    static Int3 Link(int tower) => new(2 + tower * Every, 1, 0);

    static Int3 Top(int tower) => new(2 + tower * Every, 3 + tower, 0);

    /// <summary>A flat spine with towers of eight heights on it, each held by one block; the smallest has a container on its top.</summary>
    Structure Comb()
    {
        var s = new Structure(Zone.Data.Catalogue) { Name = "Comb" };
        Block Of(string type) => Building.Make(s, Zone.Data.Catalogue.Type(type));
        for (int x = 0; x < Long; x++) for (int z = -1; z <= 1; z++) s.Set(new Int3(x, 0, z), Of("iron-plated"));
        for (int i = 0; i < Towers; i++)
        {
            s.Set(Link(i), Of("iron-plated"));
            for (int y = 2; y <= Top(i).Y; y++) for (int x = 0; x < 2; x++) for (int z = 0; z < 2; z++) s.Set(new Int3(Link(i).X + x, y, z), Of("iron-plated"));
        }
        s.Set(Top(0) + Int3.UnitY, Of("container-t1"));
        s.DirtyChunks.Clear();
        return s;
    }

    /// <summary>Every link shot out in one tick, and the tick that breaks them gone by.</summary>
    IEnumerable<int> LinksShot(Vessel v)
    {
        for (int i = 0; i < Towers; i++) v.Hits.Shot(Link(i), v.Body.WorldPoint(Link(i).ToVector3() * v.Structure.Grid.CellSize), -N.Vector3.UnitY, 1e6f, DamageType.Kinetic, wear: true);
        yield return 0;
        int left = Enumerable.Range(0, Towers).Count(i => v.Structure.Has(Link(i)));
        if (left > 0) throw new InvalidOperationException($"SET-UP MISS: {left} of the {Towers} links still stand");
    }

    /// <summary>Is the top of a tower drawn by a structure: does a chunk of it, as it is drawn now, have a corner of a face there?</summary>
    static bool Draws(Vessel v, int tower)
    {
        Vector3 at = Top(tower).ToVector3().ToGodot() + new Vector3(0.5f, 0.5f, 0.5f);
        return v.View.GetChildren().OfType<MeshInstance3D>().Where(m => m.IsVisibleInTree() && !m.IsQueuedForDeletion() && m.Mesh != null && m.Mesh.GetAabb().Grow(0.1f).HasPoint(at))
            .Any(m => m.Mesh.GetFaces().Any(p => MathF.Abs(p.Y - at.Y) < 0.2f && MathF.Abs(p.X - at.X) < 1.1f && MathF.Abs(p.Z - at.Z) < 1.1f));
    }

    IEnumerable<int> Apart()
    {
        Vector3 pad = _play.FlatSpot(_game.Start, 40f, 2f, 0.3f, span: 30f, dry: 30f, taken: p => OnBuilt(Comb(), p, 0f));
        foreach (int x in Away(pad)) yield return x;
        foreach (int x in Kept(pad)) yield return x;
        foreach (int x in Gone(pad)) yield return x;
        foreach (int x in OnTheGround(pad)) yield return x;
    }

    /// <summary>The towers of one in flight, all shot off in one tick, and the spine stopped dead in that tick, as the ground stops what is left of a ship.</summary>
    IEnumerable<int> Away(Vector3 pad)
    {
        Vessel v = Loose(Comb(), pad + new Vector3(-Long / 2f, 60f, 0f), N.Quaternion.Identity);
        int stone = v.Storage.Add("stone", 40), blocks = v.Structure.BlockCount;
        DecoPlaced set = OnTop(v, Top(0) + new Int3(1, 0, 1));
        foreach (int x in _drive.Wait(20)) yield return x; // (drawn, and falling)
        (v.Body.InParentVelocity, v.Body.InParentAngularVelocity) = (new N.Vector3(9f, -4f, 3f), new N.Vector3(0.2f, 0.7f, -0.1f)); // STAGING: it goes by and turns
        v.Binding.Teleport();
        foreach (int x in _drive.Wait(3)) yield return x;
        int drawn = Enumerable.Range(0, Towers).Count(i => Draws(v, i));
        if (stone != 40 || set == null || drawn < Towers) throw new InvalidOperationException($"SET-UP MISS: {stone} of 40 stone in it, {(set == null ? "no" : "a")} piece of furniture, {drawn} of {Towers} towers drawn");
        var before = Zone.Vessels.ToHashSet();
        var off = new List<Vessel>();
        var unseen = new List<string>();
        int frames = 0, tick = 0;
        _framed = () =>
        {
            frames++;
            for (int i = 0; i < Towers; i++)
                if (!Draws(v, i) && !off.Any(p => p.Structure.Has(Top(i)) && Draws(p, i))) unseen.Add($"tower {i} in frame {frames}");
        };
        foreach (int x in LinksShot(v)) yield return x;
        (N.Vector3 going, N.Vector3 turning) = (v.Body.InParentVelocity, v.Body.InParentAngularVelocity);
        (v.Body.InParentVelocity, v.Body.InParentAngularVelocity) = (default, default); // STAGING
        v.Binding.Teleport();
        var came = new List<int>();
        float wrong = 0f;
        for (; tick < 30 || frames < 25 && tick < 300; tick++) // (a full machine draws fewer frames than there are ticks)
        {
            List<Vessel> now = Zone.Vessels.Where(o => !before.Contains(o)).ToList();
            before.UnionWith(now);
            off.AddRange(now);
            came.Add(now.Count);
            foreach (Vessel p in now) wrong = MathF.Max(wrong, MathF.Max((p.Body.InParentVelocity - going).Length(), 10f * (p.Body.InParentAngularVelocity - turning).Length()));
            yield return 0;
        }
        _framed = null;
        string told = $"{string.Join(" ", came.Take(came.FindLastIndex(n => n > 0) + 1))} a tick from the blow's on; of {string.Join(", ", off.Select(p => p.Structure.BlockCount))} blocks";
        Check(off.Count == Towers && came.All(n => n <= Vessel.PartedATick) && came.FindLastIndex(n => n > 0) < 6 && off.Zip(off.Skip(1)).All(p => p.First.Structure.BlockCount > p.Second.Structure.BlockCount),
            $"what one blow breaks off a hull goes a few pieces a tick, the largest first, all of it in a tenth of a second ({told})");
        Check(frames >= 25 && unseen.Count == 0, $"and is seen the whole time, by the hull's look or its own ({frames} frames; {(unseen.Count == 0 ? "none missed in any" : $"MISSED {unseen.Count} times: {string.Join(", ", unseen.Take(6))}")})");
        Check(off.Count > 0 && wrong < 0.02f, $"each goes and turns as it did when it broke off, though the hull was stopped dead in that tick ({going.Length():F1} m/s; {wrong:F3} off at the most)");
        Vessel small = off.MinBy(p => p.Structure.BlockCount);
        Check(blocks == Towers + v.Structure.BlockCount + off.Sum(p => p.Structure.BlockCount) && small.Storage.Count("stone") == 40 && v.Storage.Count("stone") == 0 && small.Decos.Count == 1 && v.Decos.Count == 0,
            $"and nothing is lost: {blocks} blocks, {v.Structure.BlockCount} left and {off.Sum(p => p.Structure.BlockCount)} off it; the container's stone ({small.Storage.Count("stone")} of 40) and the piece of furniture went with the last of them ({small.Decos.Count}; {v.Decos.Count} left behind)");
        foreach (Vessel p in off.Append(v)) Zone.Remove(p);
        yield return 0;
    }

    /// <summary>A piece of the catalogue's stood on a block's top.</summary>
    DecoPlaced OnTop(Vessel v, Int3 on)
    {
        foreach (DecoPiece piece in Decor.Shared.Catalogue.Pieces.Where(p => p.Mount == DecoMount.Floor && p.Cells is { X: 1, Y: 1, Z: 1 }))
            if (_game.Builder.PlanDeco(v, piece, on, on + Int3.UnitY, 0) is { Why: null } plan && v.AddDeco(piece.Id, on + Int3.UnitY, plan.Yaw, plan.Cells, plan.Local, on: Dir.PosY) is { } set) return set;
        return null;
    }

    /// <summary>The game written down in the very tick after the blow.</summary>
    IEnumerable<int> Kept(Vector3 pad)
    {
        Vessel v = Loose(Comb(), pad + new Vector3(-Long / 2f, 60f, 0f), N.Quaternion.Identity);
        v.Storage.Add("stone", 40);
        int blocks = v.Structure.Count;
        foreach (int x in _drive.Wait(5)) yield return x;
        var before = Zone.Vessels.ToHashSet();
        foreach (int x in LinksShot(v)) yield return x;
        var written = _game.Worlds.Holders().ToList();
        List<Vessel> off = Zone.Vessels.Where(o => !before.Contains(o)).ToList();
        var ids = off.Append(v).Select(p => Slice.Game.Seeds.Record(p.Id)).ToHashSet();
        var ours = written.Where(h => ids.Contains(h.Id)).ToList();
        Check(ours.Sum(h => h.Blocks) == blocks - Towers && ours.Sum(h => h.Items["stone"]) == 40,
            $"a game written down in the tick after the blow has all of it ({ours.Count} structures, {ours.Sum(h => h.Blocks)} of {blocks - Towers} blocks, {ours.Sum(h => h.Items["stone"])} of 40 stone)");
        foreach (Vessel p in off.Append(v)) Zone.Remove(p);
        yield return 0;
    }

    /// <summary>What was left of the hull shot away whole in the tick after the blow, before any of what it broke off had a body.</summary>
    IEnumerable<int> Gone(Vector3 pad)
    {
        Vessel v = Loose(Comb(), pad + new Vector3(-Long / 2f, 60f, 0f), N.Quaternion.Identity);
        v.Storage.Add("stone", 40);
        int blocks = v.Structure.Count - Towers - Long * 3;
        foreach (int x in _drive.Wait(5)) yield return x;
        var before = Zone.Vessels.ToHashSet();
        foreach (int x in LinksShot(v)) yield return x;
        foreach (Int3 cell in v.Structure.Blocks().Select(b => b.pos).ToList()) v.Hits.Shot(cell, v.Body.WorldPoint(cell.ToVector3() * v.Structure.Grid.CellSize), -N.Vector3.UnitY, 1e6f, DamageType.Kinetic, wear: true);
        foreach (int x in _drive.Wait(8)) yield return x;
        List<Vessel> off = Zone.Vessels.Where(o => !before.Contains(o)).ToList();
        if (Zone.Vessels.Contains(v)) throw new InvalidOperationException($"SET-UP MISS: {v.Structure.Count} blocks of the spine still stand");
        Check(off.Count == Towers && off.Sum(p => p.Structure.Count) == blocks && off.Sum(p => p.Storage.Count("stone")) == 40,
            $"what broke off a hull outlives it, though that is shot away whole in the next tick ({off.Count} of {Towers} pieces, {off.Sum(p => p.Structure.Count)} of {blocks} blocks, {off.Sum(p => p.Storage.Count("stone"))} of 40 stone)");
        foreach (Vessel p in off) Zone.Remove(p);
        yield return 0;
    }

    /// <summary>One come to rest on its towers, upside down on solid ground, and every tower shot off it: the spine falls among them, and none of them goes into the ground.</summary>
    IEnumerable<int> OnTheGround(Vector3 pad)
    {
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(pad.X, pad.Z + 14f) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled(30)) yield return x;
        Playthrough.Clearing(Zone, pad, Long);
        Vessel v = Loose(Comb(), pad + new Vector3(-Long / 2f, Top(Towers - 1).Y + 2.5f, 0f), MathX.AxisAngle(N.Vector3.UnitX, MathF.PI));
        int rest = 0;
        for (int t = 0; t < 60 * 45 && rest < 60; t++)
        {
            yield return 0;
            rest = v.Body.InParentVelocity.Length() < 0.05f ? rest + 1 : 0;
        }
        if (rest < 60) throw new InvalidOperationException($"SET-UP MISS: the comb never comes to rest ({v.Body.InParentVelocity.Length():F2} m/s)");
        float was = Into(v);
        var before = Zone.Vessels.ToHashSet();
        var off = new Dictionary<Vessel, (N.Vector3 At, float Into)>();
        foreach (int x in LinksShot(v)) yield return x;
        float deepest = 0f, own = 0f, most = 0f;
        int carried = 0;
        var free = new HashSet<Vessel>(); // (what no other piece has carried yet)
        for (int t = 0; t < 60 * 6; t++)
        {
            foreach (Vessel p in Zone.Vessels.Where(o => before.Add(o) && o.Structure.Name.StartsWith(v.Structure.Name + " wreck ")).ToList())
            {
                off[p] = (p.Body.InParentPosition, Into(p));
                free.Add(p);
            }
            yield return 0;
            carried += free.RemoveWhere(p => p.Body.Frame != null);
            foreach (Vessel p in off.Keys)
            {
                float into = Into(p);
                deepest = MathF.Max(deepest, into);
                if (free.Contains(p)) own = MathF.Max(own, into);
            }
            if (t == 30) most = off.Keys.Max(p => p.Body.InParentVelocity.Length());
        }
        float lies = off.Keys.Max(Into);
        Check(off.Count == Towers && off.Values.Max(o => o.Into) < was + 0.05f && own < was + 0.1f,
            $"what lay on the ground as it broke off lies on it as it gets a body, and stays on it while nothing else carries it ({off.Count} pieces, {off.Values.Max(o => o.Into):F2} m in as they got a body and {own:F2} at the deepest after, {was:F2} as they stood; {carried} carried by another later)");
        Check(deepest < was + 0.1f && lies < 0.05f,
            $"nor does any sink into it later, carried by the piece beside it or not ({deepest:F2} m at the deepest and {lies:F2} after 6 s, {was:F2} as they stood; the fastest at {most:F1} m/s half a second on)");
        foreach (int x in Pictured(v, pad, "apart", pad + Vector3.Up * 3f, new Vector3(0f, 16f, 34f))) yield return x;
        foreach (Vessel p in off.Keys.Append(v)) Zone.Remove(p);
        yield return 0;
    }
}
