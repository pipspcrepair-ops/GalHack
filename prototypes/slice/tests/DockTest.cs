using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PlanetSurface.Fx;
using Slice.Game;
using Slice.Ui;

using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Docking shows and sounds (F70), on a fresh random world: a scout, flown by its pilot's keys, is let down onto a base's deck. Once its
/// gear holds there the docked icon lights at its controls and its clamps are heard, once; lifted off, the icon goes dark and they are
/// heard letting go, once. A craft put down docked already shows it without a sound, and one landed on the ground is not docked.
///
/// Run: tools/test.ps1 -Project prototypes/slice -Scene res://tests/DockTest.tscn
/// (windowed with -Extra '--shots=DIR' it saves the docked craft's view there, and the two sounds as WAVs.)
/// </summary>
public partial class DockTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    string _shots;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        ProcessPhysicsPriority = 100;
        _shots = OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--shots=")).Select(a => a["--shots=".Length..]).FirstOrDefault();
        if (_shots != null) System.IO.Directory.CreateDirectory(_shots);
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
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        GD.Print($"-- {_game.World} --");
        var zone = _game.Zone;
        zone.Weather.Bridge.Calm = true;
        zone.Wildlife.Frozen = true;
        Catalogue cat = zone.Data.Catalogue;
        int Heard(Sfx.Sound s) => zone.Sfx.Played[(int)s];
        bool Lit(Vessel of) => _game.Visor.StructureIcons(of).Single(i => i.Icon == HudIcon.Docked).On;

        // A base's deck, 25 m square, and a scout put 9 m over it, flying.
        Vector3 site = new Playthrough(_game).FlatSpot(_game.Survivor.WorldFeet, 45f, span: 26f);
        // The deck is set down here, not built: what the build tool fells under a structure it places (BuildTool.FellUnder) is felled
        // round the site first, or a plant left standing up through the deck holds the scout off it (canyon 7382950155578055951).
        GD.Print($"  (set-up: {Playthrough.Clearing(zone, site, 26f)} trees and boulders felled round the deck)");
        Vessel Deck()
        {
            var deck = new Structure(cat) { Name = "Deck", Mode = CoreMode.Base };
            for (int x = -12; x <= 12; x++)
                for (int z = -12; z <= 12; z++)
                    for (int y = -3; y <= 0; y++) deck.Set(new Int3(x, y, z), Building.Make(deck, cat.Type("iron-plated")));
            deck.SetCore(new Int3(12, 1, 12), Building.Make(deck, cat.CoreType), GalHack.Claims.Claim.Sleepers);
            deck.DirtyChunks.Clear();
            return Vessel.SpawnBase(zone, deck, (site + Vector3.Up * 2f).ToNumerics(), 0f);
        }
        Vessel host = Deck();
        float g = zone.Physics.Zone.Strength;
        Vessel v = Vessel.Spawn(zone, TestRows.Ours(SmallCraftOn(cat, g)), (site + Vector3.Up * 14f).ToNumerics(), 0f, landed: true);
        v.Storage.Add("energy-cell", 50);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        _game.Survivor.PlaceOutside(v.Body.Position + N.Vector3.UnitY * 4f);
        bool sat = _game.Survivor.Sit(v);
        foreach (int x in _drive.Wait(10)) yield return x;
        _game.Controls.Hold(Key.Space);
        foreach (int x in _drive.Wait(60)) yield return x;
        _game.Controls.Hold(Key.Space, false);
        foreach (int x in _drive.Wait(60)) yield return x;
        int docks = Heard(Sfx.Sound.Dock), undocks = Heard(Sfx.Sound.Undock);
        Check(sat && v.Body.ParkedOn == null && !Lit(v), $"a scout ({v.Name}) flying over the deck: its docked icon is dark");

        _game.Controls.Hold(Key.Ctrl);
        int t = 0;
        for (int still = 0; t < 60 * 20 && (t < 60 || still < 30); t++) { still = MathF.Abs(v.Body.Velocity.Y) < 0.05f ? still + 1 : 0; yield return 0; } // (till it has settled: let go on a bounce, it hovers there) // (held down on it, its thrusters push: it docks once they stop)
        _game.Controls.Hold(Key.Ctrl, false);
        foreach (int x in _drive.Wait(90)) yield return x;
        Check(v.Body.ParkedOn == host.Body && Lit(v) && Heard(Sfx.Sound.Dock) == docks + 1 && Heard(Sfx.Sound.Undock) == undocks,
            $"let down onto it in {t / 60f:F1} s and the key let go: the icon is lit and its clamps are heard, once ({Heard(Sfx.Sound.Dock) - docks}, {Heard(Sfx.Sound.Undock) - undocks} letting go)");
        if (_shots != null)
        {
            foreach (int x in _drive.Wait(20)) yield return x;
            GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_shots, "docked.png"));
            foreach (Sfx.Sound s in new[] { Sfx.Sound.Dock, Sfx.Sound.Undock }) zone.Sfx.Clip(s).SaveToWav(System.IO.Path.Combine(_shots, $"{s}.wav"));
        }

        _game.Controls.Hold(Key.Space);
        foreach (int x in _drive.Wait(120)) yield return x;
        _game.Controls.Hold(Key.Space, false);
        Check(v.Body.ParkedOn == null && !Lit(v) && Heard(Sfx.Sound.Undock) == undocks + 1 && Heard(Sfx.Sound.Dock) == docks + 1, $"lifted off: the icon goes dark, and they are heard letting go, once ({Heard(Sfx.Sound.Undock) - undocks}, {Heard(Sfx.Sound.Dock) - docks - 1} more taking hold; {v.Body.Position.Y - host.Body.Position.Y:F1} m over the deck, parked {v.Body.ParkedOn != null})");

        // One with no legs under it comes down on its hull: it lands there the same (its engines don't hold it up for good), docked on
        // the deck, and not on the ground.
        IEnumerable<int> OnItsHull(Vector3 over, bool settled = true)
        {
            _game.Survivor.StandUp();
            zone.Remove(v);
            Structure bare = SmallCraftOn(cat, g);
            foreach (Int3 leg in bare.Blocks().Where(b => bare.TypeOf(b.block).Function == "gear").Select(b => b.pos).ToList()) bare.Clear(leg);
            v = Vessel.Spawn(zone, TestRows.Ours(bare), (over + Vector3.Up * 8f).ToNumerics(), 0f, landed: true);
            v.Storage.Add("energy-cell", 50);
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            _game.Survivor.PlaceOutside(v.Body.Position + N.Vector3.UnitY * 4f);
            sat = _game.Survivor.Sit(v);
            foreach (int x in _drive.Wait(10)) yield return x;
            _game.Controls.Hold(Key.Ctrl);
            for (int k = 0; k < 60 * 8 && (settled || v.Controller.RestsOn == null); k++) yield return 0;
            _game.Controls.Hold(Key.Ctrl, false);
            if (settled) foreach (int x in _drive.Wait(120)) yield return x;
        }
        Vector3 ground = new Playthrough(_game).FlatSpot(site, 60f, span: 16f);
        foreach (int x in OnItsHull(ground)) yield return x;
        Check(sat && v.Controller.Gear == null && v.Controller.Frozen && v.Body.ParkedOn == null && !Lit(v),
            $"one with no legs comes down on its hull on the ground: landed ({v.Controller.Frozen}), and docked on nothing");
        foreach (int x in OnItsHull(site)) yield return x;
        HudLayout layout = HudLayout.Compute(new Vector2(1920, 1080), 1f);
        string named = _game.Visor.DockedTo(v, layout);
        string was = host.Name;
        host.Structure.Name = "Freeholders' Deep Orbital Ring Station Number Seven";
        string cut = _game.Visor.DockedTo(v, layout);
        float room = Visor.DockedNameAt(layout).Size.X, width = DiegeticUi.Theme.Paint.TextWidth(DiegeticUi.Theme.UiTheme.Label, (int)(12 * layout.Scale), cut);
        Check(cut.EndsWith("...") && cut.Length > 3 && host.Name.ToUpperInvariant().StartsWith(cut[..^3]) && width <= room,
            $"a long name is cut to fit its space: \"{cut}\", {width:F0} of {room:F0} px");
        host.Structure.Name = was;
        Check(sat && v.Controller.Gear == null && v.Controller.Frozen && v.Body.ParkedOn == host.Body && Lit(v),
            $"one with no legs comes down on its hull on the deck: landed ({v.Controller.Frozen}) and docked ({v.Body.ParkedOn != null}) there, {v.Body.Position.Y - host.Body.Position.Y:F2} m over it");
        v.Controller.Place(v.Body, v.Body.Position + N.Vector3.UnitY * 20f, 0f);
        foreach (int x in _drive.Wait(5)) yield return x;
        Check(v.Body.ParkedOn == null && v.Controller.RestsOn == null, $"put up in the air, it keeps no hold of the deck it lay on ({v.Controller.RestsOn?.Kind.ToString() ?? "none"})");
        foreach (int x in _drive.Wait(30)) yield return x;
        string gone = _game.Visor.DockedTo(v, layout);
        Check(named == host.Name.ToUpperInvariant() && gone == "", $"docked, the host's name stands by the icon (\"{named}\"); lifted off, it is gone (\"{gone}\")");
        docks = Heard(Sfx.Sound.Dock) - 1;

        _game.Survivor.StandUp();
        zone.Remove(v);
        v = Vessel.Spawn(zone, TestRows.Ours(SmallCraftOn(cat, g)), (site + Vector3.Up * 3f).ToNumerics(), 0f, landed: true);
        v.Settle();
        foreach (int x in _drive.Wait(90)) yield return x;
        bool onDeck = v.Body.ParkedOn == host.Body && Lit(v);
        zone.Remove(v);
        v = Vessel.Spawn(zone, TestRows.Ours(SmallCraftOn(cat, g)), (ground + Vector3.Up * 3f).ToNumerics(), 0f, landed: true);
        v.Settle();
        foreach (int x in _drive.Wait(90)) yield return x;
        Check(onDeck && !Lit(v) && Heard(Sfx.Sound.Dock) == docks + 1, $"one put down docked already shows it and makes no sound ({onDeck}); one landed on the ground is not docked");

        // The deck taken out of the world from under one, as it touches down and once it has settled: docked on nothing, it comes down.
        foreach (bool settled in new[] { false, true })
        {
            foreach (int x in OnItsHull(site, settled)) yield return x;
            bool lay = v.Controller.RestsOn == host.Body && v.Controller.Frozen == settled;
            float high = v.Body.Position.Y;
            zone.Remove(host);
            foreach (int x in _drive.Wait(60 * 8)) yield return x;
            float gap = KeelOver(v);
            Check(lay && v.Body.ParkedOn == null && v.Controller.RestsOn == null && !Lit(v) && v.Controller.Frozen && (v.Body.OnFloor || MathF.Abs(gap) < 0.1f),
                $"the deck gone from under one on its hull, {(settled ? "settled there" : "not settled yet")}: docked on nothing, and down on the ground ({(v.Body.OnFloor ? "on the floor, " : "")}its keel {gap * 100f:F0} cm over the ground under it, {high - v.Body.Position.Y:F1} m lower; it {(lay ? "lay" : "never lay")} there, landed {v.Controller.Frozen}, docked {v.Body.ParkedOn != null})");
            if (!settled) host = Deck();
        }
        _game.QueueFree();
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>
    /// How far a craft's keel is over the ground, m: the least gap between the foot of one of its lowest blocks and the ground's collision
    /// straight under it (what it lies on, as its own ground probe sees it). Down on the ground, some block touches it (nearly 0),
    /// whatever its tilt; held up, every block is clear; sunk, below 0.
    /// </summary>
    static float KeelOver(Vessel v)
    {
        Structure s = v.Structure;
        int low = s.Bounds().min.Y;
        float least = float.PositiveInfinity, half = s.Grid.CellSize * 0.5f;
        foreach (var (cell, _) in s.Cells())
        {
            if (cell.Y != low) continue;
            N.Vector3 at = v.Body.ToParent(PhysicsSandbox.Bridges.StructureBridge.CellCenter(s, cell));
            if (v.Zone.Physics.Query.Ray(at + N.Vector3.UnitY * 2f, at - N.Vector3.UnitY * 50f, GalHack.Physics.Layers.ProbeMask, v.Body, out GalHack.Physics.RayHit ground))
                least = MathF.Min(least, at.Y - half - ground.Point.Y);
        }
        return least;
    }

    Structure SmallCraftOn(Catalogue cat, float g)
    {
        for (int i = 0, seed = _game.World.Seed.GetHashCode() & 0xFFFFFF; i < 120; i++)
            if (SmallCraft.Roll(cat, CraftRole.Scout, CraftStyle.Freeholder, seed + i, g) is { } s && Building.Refused(s).Count == 0) return s;
        throw new InvalidOperationException("setup: no scout of 120 rolled");
    }
}
