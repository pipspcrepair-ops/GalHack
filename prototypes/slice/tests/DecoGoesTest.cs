using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GalHack.Claims;
using GalHack.Deco;
using GalHack.Deco.Engine;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Poi;
using Slice.Game;
using Slice.Places;
using Slice.Player;
using Slice.Vessels;
using GalHack.Testing;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using CapitalHull = PoiGenerator.Gen.CapitalHull;
using WorldProfile = PoiGenerator.Gen.WorldProfile;
using PoiState = PoiGenerator.Gen.PoiState;

namespace Slice.Tests;

/// <summary>
/// A deco goes with the block it stands on. A base's room high on a neck, a piece on its floor, its wall and its ceiling, is cut off by one
/// shot through the neck: it falls with its pieces. The blocks such pieces stand on are shot out of another room: the pieces go with them,
/// one beside them stays. A room with a force field over its open side is cut off the same way, whole, then again with the cut across the
/// field: the field goes with the part that has all four of its corners, or is gone. And a block is taken away by hand with a piece on it. On a fresh random world.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/DecoGoesTest.tscn   (-Window -Extra '--shots=dir': before and after each)
/// </summary>
public partial class DecoGoesTest : FocusScene
{
    Game.Game _game;
    Driver _drive;

    protected override double WatchdogMinutes => 8;

    protected override IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = World };
        AddChild(_game);
        _drive = new Driver(_game);
        var play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Harness.Spare(_game, "the subject is the deco pieces");
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        if (Arg("time") != null) foreach (int x in Timed(play.FlatSpot(_game.Start, 30f, 0, span: 20f))) yield return x;
        foreach (int x in CutOff(play.FlatSpot(_game.Start, 30f, Rolled.Next(6), span: 20f))) yield return x;
        foreach (bool whole in new[] { true, false })
            foreach (int x in FieldCut(play.FlatSpot(_game.Start, 30f, Rolled.Next(6), span: 20f), whole)) yield return x;
        foreach (int x in ShotOut(play.FlatSpot(_game.Start, 30f, Rolled.Next(6), span: 12f))) yield return x;
    }

    // ---- Staging ------------------------------------------------------------------------------------

    /// <summary>A room of iron 7 by 5 by 6, open on its near side (z = 0), its corner at <paramref name="at"/>.</summary>
    static void Room(Structure s, Int3 at)
    {
        for (int x = 0; x < 7; x++) for (int y = 0; y < 5; y++) for (int z = 0; z < 6; z++)
            if (y is 0 or 4 || x is 0 or 6 || z == 5) s.Set(at + new Int3(x, y, z), Building.Make(s, s.Catalogue.Type("iron-plated")));
    }

    Vessel Base(Structure s, Vector3 spot)
    {
        s.DirtyChunks.Clear();
        return Vessel.SpawnBase(_game.Zone, s, spot.ToNumerics() + new N.Vector3(0f, 0.6f, 0f), 0f);
    }

    /// <summary>Sets any of the catalogue's pieces that fits in one column of cells against a block's face, two of its sides painted.</summary>
    DecoPlaced Set(Vessel v, Int3 target, Int3 place, string what)
    {
        DecoMount mount = place.Y > target.Y ? DecoMount.Floor : place.Y < target.Y ? DecoMount.Ceiling : DecoMount.Wall;
        foreach (DecoPiece piece in Decor.Shared.Catalogue.Pieces.Where(p => p.Mount == mount && p.Cells is { X: 1, Z: 1, Y: <= 2 }).OrderBy(_ => Rolled.Next()))
        {
            var plan = _game.Builder.PlanDeco(v, piece, target, place, 0);
            if (plan.Why != null || v.AddDeco(piece.Id, place, plan.Yaw, plan.Cells, plan.Local, on: Dirs.Closest((place - target).ToVector3())) is not { } d) continue;
            v.PaintDeco(d, Dir.PosY, Paint.Solid(0xc1121f));
            v.PaintDeco(d, Dir.PosX, Paint.Solid(0x2a6f97) with { Pattern = Pattern.Hazard });
            GD.Print($"  (set-up: {what}: {piece.Id} at {place})");
            return d;
        }
        throw new InvalidOperationException($"SET-UP MISS: no piece goes {what} at {place}");
    }

    /// <summary>The pieces of a structure's with no block of it against any of their cells.</summary>
    static List<DecoPlaced> Floating(Vessel v) =>
        v.Decos.Where(d => !d.Cells.Any(c => Dirs.All.Any(w => v.Structure.Has(c + w.Vec())))).ToList();

    IEnumerable<int> Shoot(Vessel v, Int3 cell)
    {
        v.Hits.Shot(cell, v.ToWorld(StructureBridge.CellCenter(v.Structure, cell)).ToNumerics(), N.Vector3.UnitY, 1e7f, DamageType.Kinetic);
        foreach (int x in _drive.Wait(10)) yield return x;
        if (v.Structure.Has(cell)) throw new InvalidOperationException($"SET-UP MISS: the block at {cell} still stands");
    }

    IEnumerable<int> Snap(Vessel v, N.Vector3 from, N.Vector3 at, string name)
    {
        if (DisplayServer.GetName() == "headless" || Arg("shots") is not { } dir) yield break;
        Vector3 eye = v.ToWorld(from), on = v.ToWorld(at);
        _game.FixedCamera = new Transform3D(Basis.LookingAt(on - eye, Vector3.Up), eye);
        foreach (int x in _drive.Wait(40)) yield return x;
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, name + ".png");
        GD.Print(GetViewport().GetTexture().GetImage().SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
        _game.FixedCamera = null;
    }

    // ---- A section cut off ----------------------------------------------------------------------------

    IEnumerable<int> CutOff(Vector3 spot)
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Dressed", Mode = CoreMode.Base };
        Block Iron() => Building.Make(s, cat.Type("iron-plated"));
        for (int x = -2; x <= 2; x++) for (int z = 0; z < 5; z++) s.Set(new Int3(x, 0, z), Iron());
        for (int y = 1; y <= 5; y++) s.Set(new Int3(0, y, 2), Iron());
        s.SetCore(new Int3(-1, 1, 2), Building.Make(s, cat.CoreType), Claim.Sleepers);
        Int3 neck = new(1, 5, 2), room = new(2, 5, 0);
        s.Set(neck, Iron());
        Room(s, room);
        Vessel v = Base(s, spot);
        foreach (int x in _drive.Wait(30)) yield return x;
        DecoPlaced stays = Set(v, new Int3(-2, 0, 0), new Int3(-2, 1, 0), "on the part that stays");
        var goes = new[]
        {
            Set(v, room + new Int3(2, 0, 2), room + new Int3(2, 1, 2), "on the room's floor"), Set(v, room + new Int3(4, 2, 5), room + new Int3(4, 2, 4), "on its wall"),
            Set(v, room + new Int3(3, 4, 2), room + new Int3(3, 3, 2), "under its ceiling"),
        };
        // On a sill of the section's own beside the post that stays: a thin piece with its back on a wall of that post's.
        Int3 sill = new(1, 5, 4), racked = sill + Int3.UnitY;
        s.Set(sill, Iron());
        s.Set(new Int3(0, 6, 2), Iron());
        for (int z = 3; z <= 4; z++) for (int y = 6; y <= 8; y++) s.Set(new Int3(0, y, z), Iron());
        v.ApplyEdits();
        DecoPiece thin = Decor.Shared.Catalogue.Pieces.Where(p => Decor.Shared.Poi.Arrangements.BacksOnWall(p) && p.Cells is { X: 1, Z: 1, Y: <= 3 } && Spare(p) > 0.1f).OrderBy(_ => Rolled.Next()).FirstOrDefault()
            ?? throw new InvalidOperationException("SET-UP MISS: no piece that belongs at a wall is thinner than its cell");
        float Spare(DecoPiece p) => (s.Grid.CellSize - p.Depth) * 0.5f;
        var there = v.PlanDeco(thin, sill, racked, 3);
        if (there.Why != null) throw new InvalidOperationException($"SET-UP MISS: no room for {thin.Id} on the sill: {there.Why}");
        DecoPlaced rack = v.AddDeco(thin.Id, racked, there.Yaw, there.Cells, there.Local);
        // How far its back is from the wall it was set against, m.
        float Gap(DecoPlaced d) => d.Node.Transform.Origin.X - thin.Depth * 0.5f - (StructureBridge.CellCenter(s, racked).X - s.Grid.CellSize * 0.5f);
        float against = Gap(rack);
        goes = goes.Append(rack).ToArray();
        string Of(DecoPlaced d) => $"{d.Piece} at {d.Anchor} {string.Join(" ", d.Coats.Select(c => c?.Base.ToString("x6") ?? "-"))}";
        var was = goes.Select(Of).ToList();
        var places = goes.Select(d => d.Node.Transform).ToList();
        foreach (int x in Snap(v, new(4f, 8f, -13f), new(3f, 4f, 3f), "cut-1-before")) yield return x;

        var before = _game.Zone.Vessels.ToList();
        foreach (int x in Shoot(v, neck)) yield return x;
        Vessel piece = _game.Zone.Vessels.FirstOrDefault(o => !before.Contains(o) && o.IsWreck) ?? throw new InvalidOperationException("SET-UP MISS: no section was cut off");
        foreach (int x in _drive.Wait(240)) yield return x;
        places[^1] = places[^1].Translated(new Vector3(Spare(thin), 0f, 0f)); // (its wall stayed)
        var now = piece.Decos.Select(Of).ToList();
        int moved = piece.Decos.Count(d => was.IndexOf(Of(d)) is var i && (i < 0 || !d.Node.IsInsideTree() || !d.Node.Transform.IsEqualApprox(places[i])));
        Check(was.All(now.Contains) && now.Count == was.Count && moved == 0,
            $"a section cut off takes its deco pieces with it, on its floor, its wall and its ceiling, each where it stood on it and painted as it was ({now.Count(was.Contains)} of {was.Count} went, {moved} out of place)");
        float apart = piece.Decos.FirstOrDefault(d => d.Anchor == racked) is { } its ? Gap(its) : float.NaN;
        Check(MathF.Abs(against) < 0.005f && MathF.Abs(apart - Spare(thin)) < 0.005f,
            $"a thin piece on it whose wall stays behind stands in the middle of its cells there ({thin.Id}, its back {against:F2} m from the wall before, {apart:F2} m of {Spare(thin):F2} from where it was after)");
        Check(Floating(v).Count == 0 && v.Decos.Count == 1 && v.Decos[0] == stays, $"and none is left floating where it was, the one on the part that stays still there ({Floating(v).Count} floating, {v.Decos.Count} on what stays)");
        foreach (int x in Snap(v, new(4f, 8f, -13f), new(3f, 4f, 3f), "cut-2-after")) yield return x;
        _game.Zone.Remove(piece);
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(10)) yield return x;
    }

    // ---- A force field on a section cut off ------------------------------------------------------------

    /// <summary>
    /// A room on a neck, a force field over the open side of it: one shot through the neck cuts it off with the field's four corners
    /// (<paramref name="whole"/>), or the room stands in two halves, a neck to the upper one, and the cut leaves two corners on each.
    /// </summary>
    IEnumerable<int> FieldCut(Vector3 spot, bool whole)
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = whole ? "Fielded" : "Fielded in two", Mode = CoreMode.Base };
        Block Iron() => Building.Make(s, cat.Type("iron-plated"));
        for (int x = -2; x <= 2; x++) for (int z = 0; z < 5; z++) s.Set(new Int3(x, 0, z), Iron());
        for (int y = 1; y <= 5; y++) s.Set(new Int3(0, y, 2), Iron());
        s.SetCore(new Int3(-1, 1, 2), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.Set(new Int3(1, 1, 4), Building.Make(s, cat.Type("generator-t1")));
        s.Set(new Int3(-2, 1, 4), Building.Make(s, cat.Type("capacitor-t1")));
        s.Set(new Int3(-2, 1, 0), Building.Make(s, cat.Type("container-t1")));
        Int3 neck = new(1, 5, 2), room = new(2, 5, 0);
        s.Set(neck, Iron());
        Room(s, room);
        // In two halves: every block of the room's own at one height taken out but one, which the shot takes.
        Int3 cut = whole ? neck : room + new Int3(0, 2, 2);
        if (!whole)
            for (int x = 0; x < 7; x++) for (int z = 0; z < 6; z++)
                if (room + new Int3(x, 2, z) is var p && p != cut && s.Has(p)) s.Clear(p);
        Vessel v = Base(s, spot);
        v.Storage.Add(v.Power.Rules.Fuels[^1].Id, 20);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        // Over its open side, a corner in each of the opening's own.
        var f = new ForceField(room + new Int3(1, 1, 0), room + new Int3(5, 3, 0), 2, "force-field-t1") { Strength = 900f };
        for (int i = 0; i < 4; i++) Building.Place(v.Structure, f.Corner(i), Building.Make(v.Structure, ForceFields.Emitter(cat), null, f.CornerRot(i)), Claim.None);
        v.Structure.Fields.Add(f);
        v.ApplyEdits();
        foreach (int x in _drive.Wait(60)) yield return x;
        int Corners(Vessel on) => Enumerable.Range(0, 4).Count(i => on.Structure.TryGet(f.Corner(i), out Block b) && on.Structure.TypeOf(b).IsFieldEmitter);
        if (!f.Holding || Corners(v) != 4) throw new InvalidOperationException($"SET-UP MISS: the field isn't up ({Corners(v)} of its 4 corners, holding {f.Holding})");
        string name = whole ? "field-whole" : "field-in-two";
        foreach (int x in Snap(v, new(4f, 8f, -13f), new(3f, 4f, 3f), name + "-1-before")) yield return x;

        var before = _game.Zone.Vessels.ToList();
        float strength = f.Strength;
        foreach (int x in Shoot(v, cut)) yield return x;
        Vessel piece = _game.Zone.Vessels.FirstOrDefault(o => !before.Contains(o) && o.IsWreck) ?? throw new InvalidOperationException("SET-UP MISS: no section was cut off");
        foreach (int x in _drive.Wait(240)) yield return x;
        int fields = piece.Structure.Fields.Count, left = v.Structure.Fields.Count;
        string Told() => $"the section has {fields} fields and {Corners(piece)} corners, what stays {left} and {Corners(v)}";
        if (whole)
            Check(fields == 1 && left == 0 && Corners(piece) == 4 && piece.Structure.Fields[0] is var g && g.Min == f.Min && g.Max == f.Max && g.Axis == f.Axis && g.Tier == f.Tier && MathF.Abs(g.Strength - strength) < 1f && !g.Holding,
                $"a section cut off with a force field's four corners takes the field with it, its strength as it was, down with no power there ({Told()})");
        else
            Check(fields == 0 && left == 0 && Corners(piece) == 0 && Corners(v) == 0, $"a cut that leaves its corners on two pieces ends the field, its emitters gone from both ({Told()})");
        // The daylight inside each part is worked out again for what is left of it (a field still counted there after its corners went stopped it for good).
        for (int t = 0; t < 240 && !(v.View.Relit && piece.View.Relit); t++) yield return 0;
        Check(v.View.Relit && piece.View.Relit, $"after a cut {(whole ? "that takes a field whole" : "through a field")}, the daylight in both parts follows (what stays {v.View.Relit}, the section {piece.View.Relit})");
        foreach (int x in Snap(v, new(4f, 8f, -13f), new(3f, 4f, 3f), name + "-2-after")) yield return x;
        if (whole) foreach (int x in Thrown(v)) yield return x;
        _game.Zone.Remove(piece);
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(10)) yield return x;
    }

    /// <summary>STAGING: a structure's daylight worker made to throw, whatever the cause: it is reported once, and the structure's next change is lit.</summary>
    IEnumerable<int> Thrown(Vessel v)
    {
        const string planted = "a planted flood that throws";
        GalHack.Testing.Checks.Plant(planted);
        typeof(StructureMesh).GetField("_flood", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .SetValue(v.View, System.Threading.Tasks.Task.FromException<Slice.Surface.StructureSky>(new InvalidOperationException(planted)));
        foreach (int x in _drive.Wait(30)) yield return x;
        int heard = GalHack.Testing.Checks.Planted.Count(l => l.Contains(planted));
        Structure s = v.Structure;
        Int3 off = s.Blocks().Where(b => !b.block.IsFiller && s.TypeOf(b.block).Id == "iron-plated").Select(b => b.pos).OrderByDescending(p => p.Y).First();
        Building.Remove(s, off, null);
        v.ApplyEdits();
        for (int t = 0; t < 240 && !v.View.Relit; t++) yield return 0;
        Check(heard == 1 && v.View.Relit, $"a structure's daylight worker that throws is reported ({heard} times), and its next change is lit all the same ({v.View.Relit})");
    }

    /// <summary>
    /// What a block gone, a coat of paint and a look at every piece cost on the most dressed piece of a huge capital hull (--time=1, in a quiet
    /// window): told, to be compared with another build's.
    /// </summary>
    IEnumerable<int> Timed(Vector3 spot)
    {
        ulong seed = (ulong)Rolled.NextInt64();
        var lib = WorldChoice.Library;
        var site = lib.Sites.Values.First(s => s.Parts.Count > 0 && s.Parts[0].Arg("what") == "capital");
        var plan = CapitalHull.Plan(lib.Kits[site.Style], WorldProfile.Parse(site.Parts[0].Arg("tech", "mid")), new CapitalHull.Spec("liner", "huge", "long"), seed);
        Slice.Places.HullVessel.Result hull = Slice.Places.Hulks.Build(plan, _game.Zone.Data.Catalogue, PoiState.Abandoned, seed, _game.Zone.Decor).MaxBy(r => r.Decor.Count);
        Vessel v = Vessel.SpawnGroundWreck(_game.Zone, hull.Structure, spot.ToNumerics() + new N.Vector3(0f, 60f, 0f), N.Quaternion.Identity, Readied.Of(hull.Structure), seed);
        foreach (int x in v.DressSteps(hull.Decor, _game.Zone.Decor)) yield return x;
        Structure s = v.Structure;
        GD.Print($"  (timed on {s.Name}: {s.BlockCount} blocks, {v.Decos.Count} pieces, {v.Decos.Sum(d => d.Footing.Count)} blocks they are set against)");
        var under = v.Decos.Where(d => d.Footing.Count > 0).Select(d => d.Footing[0]).Distinct().OrderBy(_ => Rolled.Next()).Take(60).ToList();
        var (broke, painted, all) = (new List<double>(), new List<double>(), new List<double>());
        int gone = 0;
        FieldInfo looked = typeof(Vessel).GetField("_looked", BindingFlags.NonPublic | BindingFlags.Instance);
        long bytes = 0;
        double Took(Action look)
        {
            long before = GC.GetAllocatedBytesForCurrentThread(), at = System.Diagnostics.Stopwatch.GetTimestamp();
            look();
            double ms = System.Diagnostics.Stopwatch.GetElapsedTime(at).TotalMilliseconds;
            bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            return ms;
        }
        long most = 0;
        foreach (Int3 cell in under)
        {
            if (!s.TryGet(cell, out Block b) || b.IsFiller) continue;
            s.Set(cell, b with { Paint = default });
            painted.Add(Took(() => v.DropDecos()));
            looked?.SetValue(v, null);
            all.Add(Took(() => v.DropDecos()));
            s.Clear(cell);
            broke.Add(Took(() => gone += v.DropDecos()));
            most = Math.Max(most, bytes);
        }
        static string Of(List<double> l) => $"{l.OrderBy(x => x).ElementAt(l.Count / 2) * 1000:F1} us as a rule, {l.Skip(5).Max() * 1000:F1} at most";
        GD.Print($"  (timed over {broke.Count} blocks broken, {gone} pieces down: a block gone {Of(broke)} ({most} bytes at most); paint {Of(painted)}; every piece looked at {Of(all)})");
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(10)) yield return x;
    }

    // ---- The block itself gone --------------------------------------------------------------------------

    IEnumerable<int> ShotOut(Vector3 spot)
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Dressed too", Mode = CoreMode.Base };
        Room(s, default);
        s.SetCore(new Int3(1, 1, 4), Building.Make(s, cat.CoreType), Claim.Sleepers);
        Vessel v = Base(s, spot);
        foreach (int x in _drive.Wait(30)) yield return x;
        var on = new (Int3 Block, Int3 At, string What)[] { (new Int3(2, 0, 1), new Int3(2, 1, 1), "on the floor"), (new Int3(4, 2, 5), new Int3(4, 2, 4), "on the wall"), (new Int3(3, 4, 2), new Int3(3, 3, 2), "under the ceiling") };
        var gone = on.Select(o => Set(v, o.Block, o.At, o.What)).ToList();
        DecoPlaced beside = Set(v, new Int3(4, 0, 1), new Int3(4, 1, 1), "on the floor beside"), byHand = Set(v, new Int3(3, 0, 0), new Int3(3, 1, 0), "on the block taken by hand");
        foreach (int x in Snap(v, new(3f, 3f, -6f), new(3f, 1.6f, 3f), "shot-1-before")) yield return x;
        for (int i = 0; i < on.Length; i++)
        {
            foreach (int x in Shoot(v, on[i].Block)) yield return x;
            Check(!v.Decos.Contains(gone[i]) && !v.DecoAt(on[i].At, out _) && (!IsInstanceValid(gone[i].Node) || gone[i].Node.IsQueuedForDeletion()), $"the block a deco piece stands on shot out, {on[i].What}: the piece goes with it ({gone[i].Piece})");
        }
        Check(v.Decos.Contains(beside), $"and one on a block still there stays ({beside.Piece})");
        foreach (int x in Snap(v, new(3f, 3f, -6f), new(3f, 1.6f, 3f), "shot-2-after")) yield return x;

        Bill had = _game.Pack.Storage.Contents;
        _game.Builder.Remove(v, new Int3(3, 0, 0));
        foreach (int x in _drive.Wait(10)) yield return x;
        Bill got = _game.Pack.Storage.Contents.Without(had);
        Check(!v.Structure.Has(new Int3(3, 0, 0)) && !v.Decos.Contains(byHand) && got[DecoCatalogue.UniversalItem] == 1,
            $"a block taken away by hand with a piece on it: the piece comes down too, its deco block in the bag as if it were taken down ({byHand.Piece}; got {_game.Zone.Data.Items.Describe(got, 4)})");
        foreach (int x in Snap(v, new(3f, 3f, -6f), new(3f, 1.6f, 3f), "shot-3-by-hand")) yield return x;
    }
}
