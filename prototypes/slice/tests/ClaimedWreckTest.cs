using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using PhysicsSandbox.Bridges;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// Wrecks adrift are found as they were left (T4.3; DESIGN.md, "Find things as you left them": "freeing a world and making it again
/// undoes nothing"): in another star's orbit one wreck is claimed with a core, a few blocks taken out of it and one added; another is cut
/// and not claimed; a third is let be. The sleeper folds home, that system is put away, and folds back: each is there once, the first
/// theirs, with the same blocks and dressing, the second still cut, the third as it was.
///
/// The shortcuts, printed: the ship set down whole (Harness); the core set by the claim's own rule, with no hand on it; the blocks taken
/// out and added by the structure's.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/ClaimedWreckTest.tscn   (-Window -Extra '--shots=dir': pictures before and after)
/// </summary>
public partial class ClaimedWreckTest : FocusScene
{
    protected override double WatchdogMinutes => 20;

    Game.Game _game;
    Driver _drive;
    Spaceflight Flight => _game.Spaceflight;

    /// <summary>A wreck as it stands: whose, its blocks, its dressing and where it is.</summary>
    sealed record Left(ulong Id, string Name, bool Ours, bool Core, Dictionary<Int3, string> Blocks, List<string> Dressing);

    static Left Of(Vessel v) => new(v.Id, v.Name, v.IsPlayers, v.Structure.Core != null, v.Structure.Blocks().ToDictionary(b => b.pos, b => v.Structure.TypeOf(b.block).Id),
        v.Decos.Select(d => $"{d.Piece} at {d.Anchor}").OrderBy(x => x, StringComparer.Ordinal).ToList());

    protected override IEnumerable<int> Scenario()
    {
        if (World.WithNeighbour().FirstOrDefault() is not { } world) { Fail("no start with a star in the fold drive's reach"); yield break; }
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = world, LedgerFolder = Path.Combine(OS.GetUserDataDir(), "claimed-wreck-zones") };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Harness.Spare(_game, "the subject is the wrecks, not the body");
        int home = Flight.StarHere;
        Vessel ship = null;
        foreach (int x in _drive.Harness.Ship(v => ship = v)) yield return x;
        int star = Flight.Stars.Galaxy.Neighbours(home, (float)ship.Power.JumpReach(Spaceflight.FoldDrive)).OrderBy(_ => Rolled.Next()).First();
        foreach (int x in _drive.Harness.FoldTo(star)) yield return x;
        List<Vessel> Wrecks() => _game.Orbit.Wrecks.Where(w => w.Structure.Count > 30).OrderBy(w => w.Id).ToList();
        PlanetSurface.Skies.Orbiter round = null;
        GD.Print($"  at {Flight.Stars.Galaxy.Name(star)}: {_game.Orbit.Name} holds {_game.Orbit.Wrecks.Count()} wrecks");
        for (int i = 0; Wrecks().Count < 2 && i < Flight.SystemHere.Bodies.Count; i++)
        {
            round = Flight.SystemHere.Bodies[i];
            if (round.Spec == null) continue;
            foreach (int x in _drive.Harness.Arrive(round)) yield return x;
            foreach (int x in _drive.Harness.ToOrbit()) yield return x;
            GD.Print($"  round {round.Name}: {_game.Orbit.Name} holds {_game.Orbit.Wrecks.Count()} wrecks");
        }
        var found = Wrecks();
        if (found.Count < 2) throw new InvalidOperationException($"SET-UP MISS: no orbit round {Flight.Stars.Galaxy.Name(star)} holds two wrecks worth cutting");

        Vessel mine = found[0], cut = found[1], other = found.Count > 2 ? found[2] : null;
        string why = null;
        foreach (Int3 cell in mine.Structure.Blocks().Select(b => b.pos).SelectMany(p => Dirs.All.Select(d => p + d.Vec())).Where(p => !mine.Structure.Has(p)).Distinct().Take(400))
            if ((why = mine.ClaimWith(cell)) == null) break;
        if (why != null) throw new InvalidOperationException($"SET-UP MISS: no core seats in {mine.Name}: {why}");
        int gone = TakeOut(mine, 3), added = Add(mine), lost = TakeOut(cut, 5);
        GD.Print($"  (set-up: {mine.Name} claimed, {gone} blocks taken out of it and {added} added; {lost} taken out of {cut.Name}, unclaimed; {other?.Name ?? "no third"} let be)");
        foreach (int x in _drive.Wait(60)) yield return x;
        foreach (var (v, name) in new[] { (mine, "claimed"), (cut, "cut") }) foreach (int x in Shoot(v, $"{name}-1-left")) yield return x;
        Left was = Of(mine), wasCut = Of(cut), wasOther = other == null ? null : Of(other);

        foreach (int x in _drive.Harness.FoldTo(home)) yield return x;
        foreach (int x in _drive.Wait(120)) yield return x;
        Check(!IsInstanceValid(mine.Node), "home again, the other star's system is put away");
        foreach (int x in _drive.Harness.FoldTo(star)) yield return x;
        if (round != null)
        {
            foreach (int x in _drive.Harness.Arrive(Flight.SystemHere.Bodies.First(b => b.Anchor == round.Anchor))) yield return x;
            foreach (int x in _drive.Harness.ToOrbit()) yield return x;
        }
        foreach (int x in _drive.Wait(120)) yield return x;
        Compare(was, "the wreck claimed and changed");
        Compare(wasCut, "the wreck cut and not claimed");
        if (wasOther != null) Compare(wasOther, "the wreck let be");
        foreach (var (w, name) in new[] { (was, "claimed"), (wasCut, "cut") })
            if (_game.Orbit.Vessels.FirstOrDefault(v => v.Id == w.Id) is { } v) foreach (int x in Shoot(v, $"{name}-2-back")) yield return x;
    }

    /// <summary>A wreck come back to, against how it was left.</summary>
    void Compare(Left was, string what)
    {
        var there = _game.Orbit.Vessels.Where(v => v.Id == was.Id).ToList();
        if (!Check(there.Count == 1, $"{what}, its system put away and entered again: it is there once ({there.Count} of it)")) return;
        Left now = Of(there[0]);
        Check(now.Ours == was.Ours && now.Core == was.Core, $"{what}: {(was.Ours ? "still the sleepers', its core in it" : "still nobody's")} (theirs {now.Ours}, a core {now.Core})");
        int missing = was.Blocks.Count(b => !now.Blocks.TryGetValue(b.Key, out string t) || t != b.Value), back = now.Blocks.Keys.Count(k => !was.Blocks.ContainsKey(k));
        Check(missing == 0 && back == 0, $"{what}: every block as it was left ({was.Blocks.Count} then, {now.Blocks.Count} now: {missing} missing or changed, {back} that were gone back again)");
        Check(now.Dressing.SequenceEqual(was.Dressing), $"{what}: its dressing as it was ({was.Dressing.Count} pieces then, {now.Dressing.Count} now)");
    }

    /// <summary>Blocks taken out of a wreck's inside, none that parts it.</summary>
    static int TakeOut(Vessel v, int n)
    {
        Structure s = v.Structure;
        int out_ = 0;
        foreach (Int3 p in s.Blocks().Where(b => s.TypeOf(b.block).Id != "core" && s.TypeOf(b.block).Size.Equals(new Int3(1, 1, 1)) && Dirs.All.Count(d => s.Has(b.pos + d.Vec())) >= 4).Select(b => b.pos).ToList())
        {
            if (out_ == n) break;
            if (Dirs.All.Count(d => s.Has(p + d.Vec())) < 4) continue; // (a neighbour of one already out)
            s.Clear(p);
            out_++;
        }
        v.ApplyEdits();
        return out_;
    }

    static int Add(Vessel v)
    {
        Structure s = v.Structure;
        Block plate = Building.Make(s, v.Zone.Data.Catalogue.Type("iron-plated"));
        foreach (Int3 p in s.Blocks().Select(b => b.pos).SelectMany(p => Dirs.All.Select(d => p + d.Vec())).Where(p => !s.Has(p)).Distinct().ToList())
        {
            if (Building.Place(s, p, plate, GalHack.Claims.Claim.Sleepers) != PlaceError.None) continue;
            v.ApplyEdits();
            return 1;
        }
        return 0;
    }

    /// <summary>A picture of a wreck from ahead and above it, near enough to see its core and what is gone (windowed runs with <c>--shots</c>).</summary>
    IEnumerable<int> Shoot(Vessel v, string name)
    {
        if (DisplayServer.GetName() == "headless" || Arg("shots") is not { } dir) yield break;
        var (lo, hi) = v.Structure.Bounds();
        Vector3 mid = v.ToWorld((lo.ToVector3() + hi.ToVector3() + N.Vector3.One) * 0.5f * v.Structure.Grid.CellSize);
        float far = (hi.ToVector3() - lo.ToVector3()).Length() * v.Structure.Grid.CellSize * 0.8f + 6f;
        Vector3 sun = _game.Orbit.Space.Sun.GlobalBasis.Z, eye = mid + (sun + new Vector3(0.3f, 0.5f, 0.2f)).Normalized() * far;
        _game.FixedCamera = new Transform3D(Basis.LookingAt(mid - eye, Vector3.Up), eye);
        foreach (int x in _drive.Wait(40)) yield return x;
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, name + ".png");
        GD.Print(GetViewport().GetTexture().GetImage().SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
        _game.FixedCamera = null;
    }
}
