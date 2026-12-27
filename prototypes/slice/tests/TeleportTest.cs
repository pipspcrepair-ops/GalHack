using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Stars;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Game;
using Slice.Orbit;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Teleporters (F33), through the real game on a fresh world every run: a sealed room on the start world's ground with a booth in its
/// wall (S), a platform in the start world's orbit (O), and one at another star (P), each with a core and a capacitor. The booth seals:
/// a sleeper in the room is in a sealed room. A second sleeper stands on S's pad, under its roof. Idle, a teleporter draws nothing.
/// From P (the other star, picked from the panel): the send waits in the tunnel while S's pad is stood on, and arrives once it is
/// clear, standing on S's pad, in the start world, P's bank paying the send at once and S's nothing. S to O: up to the orbit. O to P:
/// P's star system, out of play, made again and P put back from the ledger, arriving on its pad. P's bank short of a send: CAP on its
/// pad, and the send refused with nothing taken.
///
/// The shortcuts, printed: the three structures set down whole, their banks charged; the sleepers set on pads and in the room.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/TeleportTest.tscn
/// </summary>
public partial class TeleportTest : FocusScene
{
    protected override double WatchdogMinutes => 20;

    Game.Game _game;
    Driver _drive;
    Sleeper _b;
    Sleeper A => _game.Local;
    Spaceflight Flight => _game.Spaceflight;

    /// <summary>The booth's anchor in the room's wall, and on the platforms.</summary>
    static readonly Int3 InWall = new(0, 1, 3), OnDeck = new(0, 1, -2);

    protected override IEnumerable<int> Scenario()
    {
        if (World.Having("a star in the fold drive's first reach", p => p.Galaxy.Neighbours(p.Star, Galaxy.JumpT1).Count > 0).FirstOrDefault() is not { } world)
        {
            Fail("no start with a star in the fold drive's reach");
            yield break;
        }
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = world, LedgerFolder = System.IO.Path.Combine(OS.GetUserDataDir(), "teleport-test-zones") };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Quiet(_game);
        GD.Print($"world: {_game.World}");
        if (_game.PodOf(A) is { Open: false }) foreach (int x in _drive.Tap(Key.F)) yield return x;
        BlockType tp = _game.Zone.Data.Catalogue.Type(Spaceflight.Teleporter);
        double sendMJ = -tp.Power * _game.Zone.Data.Power.SendSeconds;

        // S: the sealed room, its booth in the wall. The room holds air with the booth in it.
        Vessel s = Room(_game.Start + new Vector3(-45f, 0f, 0f));
        A.Body.PlaceAboard(s, new N.Vector3(0.5f, 0.55f, 0f));
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.Wait(90)) yield return x;
        Check(A.Suit.InSealedRoom, $"a room with a booth in its wall is sealed: a sleeper in it is in a sealed room ({A.Suit.Air?.Oxygen:F0}% air)");

        // A second sleeper on S's pad, under its roof (the booth in the game, from the room).
        foreach (int x in _drive.Harness.AddSleeper(_drive.Harness.Here(), A.Body.WorldFeet + new Vector3(0f, 0f, 3f), p => _b = p)) yield return x;
        _b.Body.PlaceAboard(s, Pad(s, InWall));
        foreach (int x in _drive.Wait(120)) yield return x;
        float stood = Off(_b.Body, s, InWall);
        Check(Flight.PadUnder(_b.Body) is var (bv, bc) && bv == s && bc == InWall && stood < 0.3f,
            $"a sleeper stands on the booth's pad, under its roof: {stood:F2} m from it after two seconds");
        foreach (int x in InBooth(s)) yield return x;

        // Idle, a teleporter draws nothing: S's bank holds but for its leak.
        double was = s.Power.ChargeMJ;
        foreach (int x in _drive.Wait(180)) yield return x;
        double leak = Leak(s, 3.5);
        Check(was - s.Power.ChargeMJ <= leak, $"idle, its teleporter draws nothing: S's bank {was:F4} -> {s.Power.ChargeMJ:F4} MJ in 3 s (its leak {leak:F4})");
        Check(Math.Abs(s.SendMW - 0.375) < 1e-9 && Math.Abs(sendMJ - 0.75) < 1e-9, $"a send draws {s.SendMW} MW for {_game.Zone.Data.Power.SendSeconds} s: {sendMJ} MJ");

        // Up to orbit in the Skiff, O beside it; then a fold to another star and P beside the ship there.
        A.Body.PlaceOutside(ClimateTest.OpenGround(_game, _game.Start).ToNumerics() + N.Vector3.UnitY * 0.3f);
        GD.Print("  (set-up: the sleeper set outside the room, by the start)");
        foreach (int x in _drive.Harness.ToOrbit()) yield return x;
        Vessel ship = null;
        foreach (int x in _drive.Harness.Ship(v => ship = v)) yield return x;
        Vessel o = Platform(_game.Zone, ship, "Orbit pad");
        double oCharged = _game.Clock;
        int home = Flight.StarHere;
        int star = Flight.Stars.Galaxy.Neighbours(home, (float)ship.Power.JumpReach(Spaceflight.FoldDrive)).OrderBy(_ => Rolled.Next()).First();
        foreach (int x in _drive.Harness.FoldTo(star)) yield return x;
        Vessel p = Platform(_game.Zone, ship, "Far pad");
        string idS = Seeds.Record(s.Id), idO = Seeds.Record(o.Id), idP = Seeds.Record(p.Id);
        A.Body.PlaceAboard(p, Pad(p, OnDeck));
        foreach (int x in _drive.Wait(30)) yield return x;
        List<TeleportPad> pads = Flight.Pads();
        Check(pads.Any(q => q.Id == idS) && pads.Any(q => q.Id == idO) && pads.Any(q => q.Id == idP),
            $"every teleporter built is a destination, any world, any star: {string.Join(", ", pads.Select(q => $"{q.Name} ({q.World}, {Flight.Away(q)})"))}");

        // P to S, from the panel: S's pad is stood on, so the send waits in the tunnel; clear, it arrives.
        double pWas = p.Power.ChargeMJ, sWas = s.Power.ChargeMJ;
        _game.Menu.OpenCore(p, p.Machines.Count);
        foreach (int x in _drive.ClickWidget($"core:teleport:{pads.FindIndex(q => q.Id == idS)}")) yield return x;
        _game.Menu.Close();
        Jump j = Flight.Jumping;
        Check(j is { Drive: Spaceflight.Teleporter, Carrier: null, Running: true } && Math.Abs(pWas - p.Power.ChargeMJ - sendMJ) <= Leak(p, 10),
            $"a send from the panel: P's bank pays {pWas - p.Power.ChargeMJ:F4} MJ at once ({j?.Drive}, {j?.Now})");
        for (int i = 0; i < 60 * 6; i++) yield return 0;
        Check(j.Now == Jump.Stage.Tunnel && A.Body.Zone != s.Zone, $"S's pad stood on: the send waits in the tunnel ({j.Now}, {j.InTunnel:F1} s in)");
        _b.Body.PlaceAboard(s, new N.Vector3(0.5f, 0.55f, 0f));
        GD.Print("  (set-up: the second sleeper stepped off the pad, into the room)");
        foreach (int x in Arrived(j, s, InWall, "P, at another star, to S on the start world's ground")) yield return x;
        Check(Math.Abs(s.Power.ChargeMJ - sWas) <= Leak(s, 30), $"S's bank, the end arrived at, pays nothing: {sWas:F4} -> {s.Power.ChargeMJ:F4} MJ");
        foreach (int x in Lit(s, () => Shot("arrival"), s.ToWorld(Pad(s, InWall) + new N.Vector3(0f, -0.2f, -1.6f)))) yield return x;

        // S to O: up to the orbit. O's core gravity off first (printed set-up): woken, a parked structure's power catches up the time it
        // stood as it stands now, and its gravity's draw would hide what the arrival costs its bank; its leak alone is left.
        o.SetGravity(false);
        GD.Print("  (set-up: O's core gravity switched off, so its bank shows the arrival's cost alone)");
        double oWas = o.Power.ChargeMJ;
        sWas = s.Power.ChargeMJ;
        Check(Flight.Teleport(Flight.Pads().First(q => q.Id == idO)) == null && Math.Abs(sWas - s.Power.ChargeMJ - sendMJ) < 1e-3,
            $"S to O: S's bank pays {sWas - s.Power.ChargeMJ:F4} MJ");
        foreach (int x in Arrived(Flight.Jumping, o, OnDeck, "S to O, the start world's orbit")) yield return x;
        double oLeak = Leak(o, _game.Clock - oCharged);
        Check(o.Power.ChargeMJ <= oWas + 1e-6 && oWas - o.Power.ChargeMJ <= oLeak,
            $"O's bank, the end arrived at in orbit, pays nothing: {oWas:F4} -> {o.Power.ChargeMJ:F4} MJ (its leak since it was charged {oLeak:F4}; a send is {sendMJ} MJ)");
        o.SetGravity(true);

        // O to P: P's star out of play now, its system made again and P put back from the ledger.
        TeleportPad far = Flight.Pads().FirstOrDefault(q => q.Id == idP);
        Check(far is { Vessel: null } && far.Star == star, $"P waits in the ledger, its star out of play ({far?.World}, star {far?.Star})");
        if (far == null) yield break;
        Check(Flight.Teleport(far) == null, "O to P, at the other star");
        foreach (int x in Arrived(Flight.Jumping, null, OnDeck, "O to P, its star system made again")) yield return x;
        p = A.Body.Aboard;
        Check(Flight.StarHere == star && p != null && Seeds.Record(p.Id) == idP, $"arrived at {Flight.Stars.Galaxy.Name(star)}, aboard {p?.Name}");
        if (p == null) yield break;

        // P's bank short of a send: CAP on its pad, the send refused, nothing taken.
        p.Power.ChargeMJ = sendMJ * 0.5;
        foreach (int x in _drive.Wait(2)) yield return x;
        double short_ = p.Power.ChargeMJ;
        p.Structure.TryGet(OnDeck, out Block block);
        string said = Flight.Teleport(Flight.Pads().First(q => q.Id == idS));
        Check(said == "CAP" && block.Alt && p.Power.ChargeMJ == short_ && Flight.Jumping?.Running != true,
            $"a bank short of a send: the pad shows CAP ({block.Alt}), the send is refused ({said}), nothing taken ({short_:F4} -> {p.Power.ChargeMJ:F4} MJ)");
        p.Power.ChargeMJ = p.Power.CapacityMJ;
        foreach (int x in _drive.Wait(2)) yield return x;
        p.Structure.TryGet(OnDeck, out block);
        Check(!block.Alt, "charged again, the pad's CAP goes");
    }

    /// <summary>
    /// The shot of a sleeper standing in A's booth (windowed runs only). Only the local sleeper has a figure (another draws nothing but
    /// its collider), so the local sleeper stands on the pad for it, seen from the room by a fixed camera; the second sleeper steps
    /// aside meanwhile and back onto the pad after.
    /// </summary>
    IEnumerable<int> InBooth(Vessel room)
    {
        if (DisplayServer.GetName() == "headless") yield break;
        N.Vector3 inRoom = new(0.5f, 0.55f, 0f), pad = Pad(room, InWall);
        _b.Body.PlaceAboard(room, new N.Vector3(-2f, 0.55f, 0f));
        A.Body.PlaceAboard(room, pad);
        foreach (int x in _drive.Wait(30)) yield return x;
        Vector3 eye = room.ToWorld(new N.Vector3(0.5f, 1.9f, -1.2f)), at = room.ToWorld(pad + N.Vector3.UnitY * 0.9f);
        _game.FixedCamera = new Transform3D(Basis.LookingAt(at - eye, Vector3.Up), eye);
        foreach (int x in Lit(room, () => Shot("in-booth"), at)) yield return x;
        _game.FixedCamera = null;
        A.Body.PlaceAboard(room, inRoom);
        _b.Body.PlaceAboard(room, pad);
        foreach (int x in _drive.Wait(60)) yield return x;
    }

    /// <summary>The room's light on, a look at a point, a shot, and the light off again (windowed runs only).</summary>
    IEnumerable<int> Lit(Vessel room, Action shot, Vector3 at)
    {
        if (DisplayServer.GetName() == "headless") yield break;
        room.SwitchBlocks(t => t.IsLight, true);
        foreach (int x in _drive.LookAt(at, 20)) yield return x;
        shot();
        room.SwitchBlocks(t => t.IsLight, false);
    }

    /// <summary>Waits a send through and checks it arrived standing on the pad (the structure given, or any).</summary>
    IEnumerable<int> Arrived(Jump j, Vessel at, Int3 cell, string what)
    {
        foreach (int x in Harness.Jumping(j)) yield return x;
        foreach (int x in _drive.Wait(90)) yield return x;
        Vessel on = A.Body.Aboard;
        float off = on == null ? float.MaxValue : Off(A.Body, on, cell);
        Check(j.Now == Jump.Stage.Done && on != null && (at == null || on == at) && A.Body.Zone == on.Zone && off < 0.35f,
            $"{what}: arrived standing on its pad ({j.Now}{(j.Trouble != null ? $": {j.Trouble}" : "")}, aboard {on?.Name ?? "nothing"}, {off:F2} m from the pad after 1.5 s, in {A.Body.Zone.Name})");
    }

    static N.Vector3 Pad(Vessel v, Int3 cell)
    {
        v.Structure.TryGet(cell, out Block b);
        return Spaceflight.PadAt(v.Structure, cell, b);
    }

    /// <summary>How far a sleeper's feet are from a structure's teleporter's pad; far off if it has none there.</summary>
    static float Off(Survivor s, Vessel v, Int3 cell) =>
        v.Structure.TryGet(cell, out Block b) && v.Structure.TypeOf(b).IsTeleporter ? N.Vector3.Distance(s.Body.WorldPosition, v.Body.InParentPoint(Pad(v, cell))) : float.MaxValue;

    static double Leak(Vessel v, double seconds) => v.Power.CapacityMJ * v.Power.Rules.LeakPerHour * seconds / 3600 + 1e-6;

    /// <summary>A sealed iron room 7 m across inside, 3 m tall, a teleporter's booth in its wall opening into it (its back the wall's face), a core and a capacitor.</summary>
    Vessel Room(Vector3 near)
    {
        var text = new System.Text.StringBuilder("schema galhack.blueprint\nversion 1\nname \"Ground pad\"\ngrid 1m\nmode base\ngravity off\n");
        for (int y = 0; y <= 4; y++)
        for (int z = -4; z <= 4; z++)
        for (int x = -4; x <= 4; x++)
            if ((y == 0 || y == 4 || Math.Abs(x) == 4 || Math.Abs(z) == 4) && !(z == 4 && x is 0 or 1 && y is >= 1 and <= 3)) text.Append($"block {x} {y} {z} iron-plated\n");
        text.Append($"block {InWall.X} {InWall.Y} {InWall.Z} teleporter\nblock 3 1 3 core\nblock -3 1 3 capacitor-t1\nblock -2 3 3 light\n");
        Vessel v = Vessel.SpawnBase(_game.Zone, Load(text.ToString()), (new Playthrough(_game).FlatSpot(near, 0f, span: 7f) + Vector3.Up * 4f).ToNumerics(), 0f);
        v.SwitchBlocks(t => t.IsLight, false); // on for the shots alone: its draw stays out of the banks' checks
        return Charged(v);
    }

    /// <summary>A deck 5 m square with a teleporter, a core and a capacitor on it, its gravity on, 60 m off the ship.</summary>
    Vessel Platform(SurfaceZone zone, Vessel ship, string name)
    {
        var text = new System.Text.StringBuilder($"schema galhack.blueprint\nversion 1\nname \"{name}\"\ngrid 1m\nmode base\ngravity on\n");
        for (int z = -2; z <= 2; z++)
        for (int x = -2; x <= 2; x++) text.Append($"block {x} 0 {z} iron-plated\n");
        text.Append($"block {OnDeck.X} {OnDeck.Y} {OnDeck.Z} teleporter\nblock -2 1 2 core\nblock 2 1 2 capacitor-t1\n");
        Vessel v = Vessel.SpawnBase(zone, Load(text.ToString()), ship.Body.InParentPosition + new N.Vector3(60f, 0f, 0f), 0f);
        return Charged(v);
    }

    Structure Load(string text)
    {
        Structure s = Blueprint.Load(text, _game.Zone.Data.Catalogue, out List<string> errors);
        if (s == null || errors.Count > 0) throw new InvalidOperationException($"set-up: a teleporter's blueprint: {string.Join("; ", errors)}");
        return TestRows.Ours(s);
    }

    static Vessel Charged(Vessel v)
    {
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        GD.Print($"  (set-up: {v.Name} set down whole in {v.Zone.Name}, its bank charged: {v.Power.CapacityMJ:F1} MJ)");
        return v;
    }

    /// <summary>The last frame drawn, when there is a window, to the worktree's .proof/teleporter.</summary>
    void Shot(string name)
    {
        if (DisplayServer.GetName() == "headless") return;
        string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "..", ".proof", "teleporter"));
        System.IO.Directory.CreateDirectory(dir);
        string file = System.IO.Path.Combine(dir, $"game-{name}.png");
        Error err = GetViewport().GetTexture().GetImage().SavePng(file);
        GD.Print(err == Error.Ok ? $"  shot {file}" : $"  could not save {file}: {err}");
    }
}
