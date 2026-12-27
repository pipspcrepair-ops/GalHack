using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Construction;
using Slice.Player;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Wall panels and the floor on a player's own blocks (T7.39; owner, 24 Dec: "Your picks on all counts."), by hand in the real game: the paint gun
/// set to panels on its table covers the walls, the ceiling and the floor of a room the player stands in, a side at a time with the button held, using
/// nothing up and leaving the paint; one set of sheets runs on over each wall whichever side was done first; the other button bares
/// a side; a window and a device take none, a slope does; and what was laid is there in the structure's blueprint and once it is loaded again. Carpet, picked by
/// itself, goes on floors alone, comes off again and keeps the paint (owner, 24 Dec: "Carpet texture on floors in living areas").
/// With a window, pictures of the room (--dir=).
///
/// The shortcuts, printed: the room set down whole; the sleeper stood in it; the paint gun put in hand.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/PanelsTest.tscn
/// </summary>
public partial class PanelsTest : FocusScene
{
    protected override double WatchdogMinutes => 10;

    Game.Game _game;
    Driver _drive;
    Vessel _v;
    Structure S => _v.Structure;

    /// <summary>Where a set-in lamp stands out of the port wall, a closed side of it seen from the middle of the room.</summary>
    static readonly Int3 Lamp = new(-3, 2, 2);

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        (_game, _drive) = (Play.Game, Play.Drive);
        Quiet(_game);
        BuildTool gun = _game.Builder;
        _v = Room();
        _game.Local.Body.PlaceAboard(_v, new N.Vector3(0f, 0.55f, 0f));
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in Play.PaintGun()) yield return x;
        string before = Blueprint.Save(S);
        var items = _game.Zone.Data.Items.Items;
        int Held() => items.Sum(i => _game.Pack[i.Id]);
        int bag = Held();

        // The far wall, heavy, begun in the middle; the wall to starboard, smooth, begun at its top; the ceiling; the floor.
        foreach (int x in Set("panel:Heavy")) yield return x;
        Check(gun.Panel == LiningKind.Heavy, $"the paint gun's table sets it to heavy panels ({gun.Panel})");
        var far = Sides(new(-3, 1, -4), new(3, 3, -4), Dir.PosZ).OrderBy(c => Math.Abs(c.At.X) + Math.Abs(c.At.Y - 2)).ToList();
        foreach (int x in Lay(far)) yield return x;
        foreach (int x in Set("panel:Smooth")) yield return x;
        var side = Sides(new(4, 1, -3), new(4, 3, 3), Dir.NegX).OrderByDescending(c => c.At.Y).ToList();
        foreach (int x in Lay(side)) yield return x;
        var over = Sides(new(-3, 4, -3), new(3, 4, 3), Dir.NegY);
        foreach (int x in Lay(over)) yield return x;
        var floor = Sides(new(-3, 0, -3), new(3, 0, 3), Dir.PosY);
        foreach (int x in Lay(floor)) yield return x;

        foreach (var (what, sides, kind) in new[] { ("a wall", far, LiningKind.Heavy), ("another", side, LiningKind.Smooth), ("the ceiling", over, LiningKind.Smooth), ("the floor", floor, LiningKind.Smooth) })
        {
            var laid = sides.Where(c => Open(c.At, c.Side)).Select(c => S.LiningAt(c.At, c.Side)).ToList();
            var starts = laid.Where(l => l.Kind != LiningKind.None).Select(l => (l.Across, l.Up)).Distinct().ToList();
            Check(laid.Count > 15 && laid.All(l => l.Kind == kind) && starts.Count == 1 && (sides[0].Side.Axis() == 1 || starts[0].Up == 2),
                $"the button held covers {what} from where the player stands, in one run of sheets from the floor ({laid.Count(l => l.Kind == kind)} of {laid.Count} sides {kind}, beginning {string.Join(", ", starts)})");
        }
        Check(Held() == bag && far.Concat(side).Concat(over).Concat(floor).All(c => Building.PaintOf(S, c.At, c.Side) == Coat(c.At)),
            $"it uses nothing up and leaves the paint as it was (the bag holds {Held()} things, {bag} before)");

        // What takes none: glass, a device, and a set-in lamp's glass; its closed sides take them, and so does a slope (its ramp is its top's side).
        var refused = new List<string>();
        foreach (var (what, at, on, takes) in new[] { ("a window", new Int3(0, 2, 4), Dir.NegZ, false), ("a slope", new Int3(-3, 1, 3), Dir.PosY, true), ("a device", new Int3(3, 1, 3), Dir.NegZ, false),
            ("a set-in lamp's glass", Lamp, Dir.PosX, false), ("its closed side", Lamp, Dir.NegZ, true) })
        {
            foreach (int x in _drive.HoldPrimary(_v.ToWorld(Mid(at, what == "a slope" ? Dir.NegZ : on)), 6)) yield return x;
            string said = gun.Verdict;
            refused.Add($"{what}: {said}{(said.EndsWith("TAKES NO PANELS") == !takes && S.LiningAt(at, on).Kind != LiningKind.None == takes && (takes || S.RecordAt(at).Lined.None) ? "" : " <-- WRONG")}");
        }
        Check(!refused.Any(r => r.Contains("WRONG")), $"glass and a device take none, a slope does, and the gun says so ({string.Join("; ", refused)})");
        foreach (int x in Pictures("laid")) yield return x;

        // Kept: in the blueprint, read back the same; the plain room's own text says nothing of panels.
        string kept = Blueprint.Save(S);
        Structure back = Blueprint.Load(kept, _game.Zone.Data.Catalogue, out var errors);
        int covered = S.Blocks().Sum(b => Dirs.All.Count(d => S.LiningAt(b.pos, d).Kind != LiningKind.None));
        bool same = back != null && errors.Count == 0 && S.Blocks().All(b => Dirs.All.All(d => S.LiningAt(b.pos, d) == back.LiningAt(b.pos, d)));
        Check(same && covered > 100 && !before.Contains("lined="), $"the room's blueprint keeps them ({covered} sides, {(back == null ? "not loaded" : "the same once loaded")}); the room before had none in its own");

        // One side bared again, its paint left; the pick key takes the panel there into the gun.
        (Int3 At, Dir Side) one = far[0];
        foreach (int x in _drive.LookAt(_v.ToWorld(Mid(one.At, one.Side)), 4)) yield return x;
        string named = gun.Verdict;
        foreach (int x in _drive.Tap(Key.Q)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        LiningKind? picked = gun.Panel;
        foreach (int x in TakeOff()) yield return x;
        Check(named.Contains("Heavy panels") && picked == LiningKind.Heavy && S.LiningAt(one.At, one.Side).Kind == LiningKind.None && S.LiningAt(far[1].At, far[1].Side).Kind == LiningKind.Heavy && Building.PaintOf(S, one.At, one.Side) == Coat(one.At),
            $"the gun names what is there, the pick key takes it, and the other button takes the panel off that side alone and leaves its paint (\"{named}\", then {picked}, then {S.LiningAt(one.At, one.Side).Kind})");

        // Turned a quarter, a floor's plates lie the other way; the ones beside it stay as they lie.
        (Int3 At, Dir Side) tile = floor.First(c => Open(c.At, c.Side) && c.At.X == 0 && c.At.Z == 0), next = (tile.At + new Int3(1, 0, 0), Dir.PosY);
        foreach (int x in _drive.Tap(Key.R)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        foreach (int x in _drive.HoldPrimary(_v.ToWorld(Mid(tile.At, tile.Side)), 6)) yield return x;
        Check(gun.PanelTurned && S.LiningAt(tile.At, tile.Side).Kind == LiningKind.Cross && S.LiningAt(next.At, next.Side).Kind == LiningKind.Smooth,
            $"the turning key turns the plate laid on a floor a quarter, and only that one ({S.LiningAt(tile.At, tile.Side).Kind}, {S.LiningAt(next.At, next.Side).Kind} beside it)");

        // A colour picked puts the gun back to paint: sprayed over a panel, both are there.
        foreach (int x in Set("base:0a9396")) yield return x;
        foreach (int x in _drive.HoldPrimary(_v.ToWorld(Mid(far[1].At, far[1].Side)), 6)) yield return x;
        Check(gun.Panel == null && Building.PaintOf(S, far[1].At, far[1].Side)?.Base == 0x0a9396 && S.LiningAt(far[1].At, far[1].Side).Kind == LiningKind.Heavy, $"a colour picked puts it back to paint, which goes over the panel ({gun.Verdict})");

        // Carpet: picked by itself, over the steel on part of the floor; a wall takes none.
        foreach (int x in Set("panel:Carpet")) yield return x;
        var rug = floor.Where(c => c.At.Z < 0 && Open(c.At, c.Side)).ToList();
        var rest = floor.Where(c => c.At.Z >= 0 && Open(c.At, c.Side)).ToDictionary(c => c.At, c => S.LiningAt(c.At, c.Side));
        foreach (int x in _drive.HoldPrimary(_v.ToWorld(Mid(far[2].At, far[2].Side)), 6)) yield return x;
        string wall = gun.Verdict;
        foreach (int x in Lay(rug, LiningKind.Carpet)) yield return x;
        int soft = rug.Count(c => S.LiningAt(c.At, c.Side).Kind == LiningKind.Carpet);
        Check(gun.Panel == LiningKind.Carpet && rug.Count > 10 && soft == rug.Count && rest.All(r => S.LiningAt(r.Key, Dir.PosY) == r.Value) && Held() == bag && rug.All(c => Building.PaintOf(S, c.At, c.Side) == Coat(c.At)),
            $"carpet picked on the table goes over the steel floor where it is laid and nowhere else, for nothing, the paint as it was ({soft} of {rug.Count} sides, \"{gun.Verdict}\")");
        Check(wall.EndsWith("CARPET GOES ON FLOORS") && S.LiningAt(far[2].At, far[2].Side).Kind == LiningKind.Heavy, $"a wall takes no carpet, and the gun says so (\"{wall}\", {S.LiningAt(far[2].At, far[2].Side).Kind})");
        foreach (int x in Pictures("carpet")) yield return x;
        Structure again = Blueprint.Load(Blueprint.Save(S), _game.Zone.Data.Catalogue, out errors);
        Check(errors.Count == 0 && rug.All(c => again.LiningAt(c.At, c.Side).Kind == LiningKind.Carpet), "the room's blueprint keeps its carpet");

        // The pick key takes steel, then carpet; the other button takes the carpet off one side; a coat goes over what is left and lays none where it is bare.
        (Int3 At, Dir Side) hard = (rest.Keys.First(p => p.X == 1 && p.Z == 1), Dir.PosY), off = rug.First(c => c.At.X == 0 && c.At.Z == -2), left = rug.First(c => c.At.X == 1 && c.At.Z == -2);
        var took = new List<LiningKind?>();
        foreach (var c in new[] { hard, off })
        {
            foreach (int x in _drive.LookAt(_v.ToWorld(Mid(c.At, c.Side)), 4)) yield return x;
            foreach (int x in _drive.Tap(Key.Q)) yield return x;
            foreach (int x in _drive.Wait(2)) yield return x;
            took.Add(gun.Panel);
        }
        foreach (int x in TakeOff()) yield return x;
        Check(took[0] == LiningKind.Smooth && took[1] == LiningKind.Carpet && S.LiningAt(off.At, off.Side).Kind == LiningKind.None && S.LiningAt(left.At, left.Side).Kind == LiningKind.Carpet && Building.PaintOf(S, off.At, off.Side) == Coat(off.At),
            $"the pick key tells carpet from steel, and the other button takes it off that side alone and leaves its paint ({string.Join(", ", took)}, then {S.LiningAt(off.At, off.Side).Kind})");
        foreach (int x in Set("base:7a4a2a")) yield return x;
        foreach (var c in new[] { off, left }) foreach (int x in _drive.HoldPrimary(_v.ToWorld(Mid(c.At, c.Side)), 6)) yield return x;
        Check(new[] { off, left }.All(c => Building.PaintOf(S, c.At, c.Side)?.Base == 0x7a4a2a) && S.LiningAt(off.At, off.Side).Kind == LiningKind.None && S.LiningAt(left.At, left.Side).Kind == LiningKind.Carpet,
            $"paint goes over carpet and leaves it, and painting a bare floor lays none ({S.LiningAt(left.At, left.Side).Kind}, {S.LiningAt(off.At, off.Side).Kind})");
        _game.QueueFree();
        yield return 0;
    }

    /// <summary>The other button, held a moment on what the sleeper looks at.</summary>
    IEnumerable<int> TakeOff()
    {
        _game.Controls.SecondaryPressed = _game.Controls.Secondary = true;
        foreach (int x in _drive.Wait(3)) yield return x;
        _game.Controls.Secondary = false;
        foreach (int x in _drive.Wait(2)) yield return x;
    }

    static Paint Coat(Int3 p) => Paint.Solid(p.Y == 0 ? 0x54585cu : 0xd8d3c6u);

    static List<(Int3 At, Dir Side)> Sides(Int3 lo, Int3 hi, Dir side)
    {
        var all = new List<(Int3, Dir)>();
        for (int x = lo.X; x <= hi.X; x++) for (int y = lo.Y; y <= hi.Y; y++) for (int z = lo.Z; z <= hi.Z; z++) all.Add((new(x, y, z), side));
        return all;
    }

    /// <summary>The middle of a block's side, the structure's frame.</summary>
    N.Vector3 Mid(Int3 at, Dir side)
    {
        Int3 d = side.Vec();
        return StructureBridge.CellCenter(S, at) + new N.Vector3(d.X, d.Y, d.Z) * (S.Grid.CellSize * 0.5f);
    }

    /// <summary>A side one can cover: its block takes panels, and nothing stands against it.</summary>
    bool Open(Int3 at, Dir side) => S.TakesLining(at, side) && !S.TryGetBlock(at + side.Vec(), out _, out _);

    /// <summary>Sprays each side in turn, the button held, from where the sleeper stands, till it has a covering (or the one named).</summary>
    IEnumerable<int> Lay(List<(Int3 At, Dir Side)> sides, LiningKind? till = null)
    {
        foreach (var (at, side) in sides)
            if (Open(at, side))
                foreach (int x in _drive.HoldPrimary(_v.ToWorld(Mid(at, side)), 12, () => S.LiningAt(at, side).Kind is not LiningKind.None and var k && (till == null || k == till))) yield return x;
    }

    /// <summary>Picks a tile on the gun's table, as a player does: the shape key, the page, the tile, the shape key.</summary>
    IEnumerable<int> Set(string tile)
    {
        foreach (int x in _drive.Tap(Key.B)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        for (int i = 0; i < 20 && !_game.Menu.Tiles.Pages[_game.Menu.Tiles.Page].Tiles.Any(t => t.Id == tile); i++)
        {
            foreach (int x in _drive.Tap(Key.N)) yield return x;
            foreach (int x in _drive.Wait(1)) yield return x;
        }
        foreach (int x in _drive.ClickWidget($"tile:{tile}")) yield return x;
        if (tile == "panel:Heavy") foreach (int x in Pictures("table", whole: false)) yield return x;
        foreach (int x in _drive.Tap(Key.B)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
    }

    IEnumerable<int> Pictures(string name, bool whole = true)
    {
        if (Arg("dir") is not string dir || DisplayServer.GetName() == "headless") yield break;
        foreach (var (view, to) in whole ? new[] { ("far", new N.Vector3(0.5f, 1.7f, -3.5f)), ("side", new N.Vector3(3.5f, 1.7f, -1.5f)), ("floor", new N.Vector3(0.5f, 0.5f, -2.5f)) } : new[] { ("", default(N.Vector3)) })
        {
            if (whole) foreach (int x in _drive.LookAt(_v.ToWorld(to), 12)) yield return x;
            foreach (int x in _drive.Wait(3)) yield return x;
            Error err = GetViewport().GetTexture().GetImage().SavePng($"{dir}/panels-{name}{(view == "" ? "" : "-" + view)}.png");
            GD.Print(err == Error.Ok ? $"  shot panels-{name}-{view}" : $"  could not save it: {err}");
        }
    }

    /// <summary>A plain room of the player's, 7 by 7 m and 3 high: iron plate painted light, a window, a slope in a corner, a locker, lamps in its ceiling and a set-in one out of a wall.</summary>
    Vessel Room()
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Room", Mode = CoreMode.Base };
        for (int x = -4; x <= 4; x++) for (int y = 0; y <= 4; y++) for (int z = -4; z <= 4; z++)
        {
            if (x is > -4 and < 4 && y is > 0 and < 4 && z is > -4 and < 4) continue;
            var at = new Int3(x, y, z);
            s.Set(at, Building.Make(s, cat.Type(x is 0 or 1 && y == 2 && z == 4 ? "glass-plated" : "iron-plated")));
            foreach (Dir d in Dirs.All) Building.PaintFace(s, at, d, Coat(at));
        }
        s.Set(new Int3(-3, 1, 3), Building.Make(s, cat.Type("iron-plated"), shape: cat.Shape("slope")));
        s.Set(new Int3(3, 1, 3), Building.Make(s, cat.Type("container-t1")));
        int down = Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == Dir.PosY && Orientations.ToWorld(o, Dir.PosY) == Dir.PosZ);
        foreach (int x in new[] { -2, 2 }) s.Set(new Int3(x, 3, 0), Building.Make(s, cat.Type("light"), rot: down));
        int off = Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == Dir.NegX); // (its back to the port wall)
        s.Set(Lamp, Building.Make(s, cat.Type("light"), rot: off, style: Array.FindIndex(cat.Type("light").Styles, l => l.Look == "lamp-set-in")));
        s.SetCore(new Int3(0, 5, 0), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.Set(new Int3(-2, 5, 0), Building.Make(s, cat.Type("generator-t1")));
        s.Set(new Int3(2, 5, 0), Building.Make(s, cat.Type("capacitor-t1")));
        s.DirtyChunks.Clear();
        Vector3 at0 = Play.FlatSpot(_game.Start + new Vector3(-45f, 0f, 0f), 0f, span: 10f);
        Vessel v = Vessel.SpawnBase(_game.Zone, TestRows.Ours(s), new N.Vector3(at0.X, at0.Y + 4f, at0.Z), 0f);
        v.Storage.Add("biofuel", 50);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        GD.Print($"  (set-up: {v.Name} set down whole)");
        return v;
    }
}
