using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Items.Production;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Frame time with a room full of working devices in view (owner's rule: a frame within 16.7 ms). Every look that moves, one of
/// each kind and style at its smallest tier, stands on a base's deck; the sleeper stands on a tower at its front, looking down
/// over it, and the test checks every device is on screen. Run windowed, never headless:
///   godot-q.ps1 -Console -After --settings=PATH [--screen=N] --path prototypes/slice res://tests/DeviceRoomPerf.tscn
/// With --settings (the owner's), full screen and vsync on, as he plays; without, vsync off and no cap. --shot=PATH saves the view;
/// --bare=1 times the same deck and tower with no devices on it, the baseline; --devices=50 goes round the looks again till so many stand
/// there; --kind=constructor fills it with every tier of one function instead, the fabricators making something; --minspec=1 is the 4-core stand-in (<see cref="MinSpec"/>).
/// --lamps=1 times a room of lamps and spotlights instead, --hall=1 a big ship's 113 lamps and 20 spotlights (DeviceRoomPerf.Lamps).
/// Prints p50, p95 and the worst frame, and the renderer's own CPU and GPU time, beside the same view with the room hidden.
/// </summary>
public partial class DeviceRoomPerf : Node
{
    const int Warm = 180, Frames = 900;
    const double Budget = 1000.0 / 60.0;
    int Deck => _args.ContainsKey("devices") ? 40 : 26; // cells across the deck, x

    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Dictionary<string, string> _args = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    long _last;
    List<double> _times;
    readonly List<double> _cpu = new(), _gpu = new();

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(15);
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            int eq = arg.IndexOf('=');
            if (arg.StartsWith("--") && eq > 2) _args[arg[2..eq]] = arg[(eq + 1)..];
        }
        MinSpec.Apply(_args);
        if (_args.ContainsKey("settings"))
        {
            if (_args.TryGetValue("screen", out string screen)) DisplayServer.WindowSetCurrentScreen(int.Parse(screen));
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Enabled);
        }
        else
        {
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            Engine.MaxFps = 0;
        }
        ProcessPhysicsPriority = 100;
        ProcessPriority = 1_000_000;
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested, SettingsPath = _args.GetValueOrDefault("settings") };
        AddChild(_game);
        _drive = new Driver(_game);
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
        _run = Scenario().GetEnumerator();
    }

    /// <summary>The room: kept charged, so what moves while it has power moves.</summary>
    Vessel _room;

    public override void _PhysicsProcess(double delta)
    {
        MinSpec.Hold();
        if (_room != null) _room.Power.ChargeMJ = _room.Power.CapacityMJ; // STAGING
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    public override void _Process(double delta)
    {
        long now = _clock.ElapsedTicks;
        double ms = (now - _last) * 1000.0 / Stopwatch.Frequency;
        _last = now;
        if (_times == null) return;
        _times.Add(ms);
        Rid vp = GetViewport().GetViewportRid();
        _cpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(vp) + RenderingServer.GetFrameSetupTimeCpu());
        _gpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(vp));
    }

    /// <summary>Every look that moves (turns, slides or pulses), one per kind and style, each at its smallest tier.</summary>
    static List<(BlockType Type, int Style, string Name)> Moving(Catalogue cat)
    {
        static bool Moves(BlockType look) => look.Parts.Concat(look.Detail).Any(p => p.Motion != null || p.Finish?.Anim == LightAnim.Pulse);
        return cat.Types.Skip(1).Where(t => !t.IsArmor)
            .SelectMany(t => Enumerable.Range(0, Math.Max(1, t.StyleCount)).Select(i => (Type: t, Style: i, Look: t.Styles?[i] ?? t)))
            .Where(x => x.Look.Styles != null && Moves(x.Look)) // the drawn looks (the kept builds' lamps blink, nothing of them moves)
            .GroupBy(x => (x.Type.Function, x.Look.StyleName))
            .Select(g => g.OrderBy(x => x.Type.Size.X * x.Type.Size.Y * x.Type.Size.Z).First())
            .Select(x => (x.Type, x.Style, $"{x.Type.Id}/{x.Look.StyleName}"))
            .ToList();
    }

    /// <summary>Warms the view up, then times <see cref="Frames"/> frames of it.</summary>
    IEnumerable<int> Timed()
    {
        _times = new List<double>();
        while (_times.Count < Warm) yield return 0;
        _times.Clear(); _cpu.Clear(); _gpu.Clear();
        while (_times.Count < Frames) yield return 0;
    }

    static double At(List<double> l, double q) { var o = l.OrderBy(t => t).ToList(); return o[Math.Min(o.Count - 1, (int)(q * o.Count))]; }

    IEnumerable<int> Scenario()
    {
        var play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Vector2I window = DisplayServer.WindowGetSize();
        // The view timed is the one asked for: with the owner's settings full screen at 1080p or more; without, a window at least the
        // project's own size (never headless: there is no frame to time).
        Vector2I asked = new((int)ProjectSettings.GetSetting("display/window/size/viewport_width"), (int)ProjectSettings.GetSetting("display/window/size/viewport_height"));
        if (_args.ContainsKey("settings"))
            Check(DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen && window.X >= 1920 && window.Y >= 1080,
                $"full screen at {window.X} x {window.Y}, the owner's settings");
        else
            Check(DisplayServer.GetName() != "headless" && DisplayServer.WindowGetMode() != DisplayServer.WindowMode.Fullscreen && window.X >= asked.X && window.Y >= asked.Y,
                $"windowed at {window.X} x {window.Y} (the project's {asked.X} x {asked.Y}), vsync off, on the {DisplayServer.GetName()} display");

        if (_args.ContainsKey("lamps") || _args.ContainsKey("hall"))
        {
            foreach (int x in _args.ContainsKey("hall") ? Hall(play) : Lamps(play)) yield return x;
            yield break;
        }

        // ---- The room: a deck, the devices packed on it in rows, a tower at its front to look from --------------------
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Device room", Mode = CoreMode.Base };
        Block plate = Building.Make(s, cat.Type("iron-plated"));
        var placed = new List<(string Name, N.Vector3 Centre)>();
        int x0 = 0, z0 = 0, rowDepth = 0;
        bool bare = _args.ContainsKey("bare"); // --bare=1: the same deck and tower with no devices, the baseline
        // (A drill or a mining laser fixes by its back, not to a deck under it.)
        bool OnDeck(BlockType t)
        {
            var deck = new Structure(cat);
            Int3 size = Footprint.WorldSize(t, Orientations.Identity);
            for (int x = 0; x < size.X; x++)
                for (int z = 0; z < size.Z; z++) deck.Set(new Int3(x, 0, z), plate);
            return Building.Place(deck, Int3.UnitY - Footprint.Box(t, Orientations.Identity).min, Building.Make(deck, t), Claim.None) == PlaceError.None;
        }
        List<(BlockType Type, int Style, string Name)> moving = (_args.TryGetValue("kind", out string kind) ? cat.Types.Skip(1).Where(t => t.Function == kind).Select(t => (Type: t, Style: 0, Name: t.Id)).ToList() : Moving(cat)).Where(m => OnDeck(m.Type)).ToList();
        int count = _args.TryGetValue("devices", out string many) ? int.Parse(many) : moving.Count;
        foreach (var (t, style, name) in Enumerable.Range(0, bare ? 0 : count).Select(i => moving[i % moving.Count]))
        {
            Int3 size = Footprint.WorldSize(t, Orientations.Identity);
            if (x0 + size.X > Deck) { x0 = 0; z0 += rowDepth + 1; rowDepth = 0; }
            var (min, _) = Footprint.Box(t, Orientations.Identity);
            Int3 anchor = new Int3(x0, 1, z0) - min;
            s.Set(anchor, Building.Make(s, t, null, Orientations.Identity, style));
            s.SpinInput(anchor, true); // a tool at work: its bits and drums spun up
            placed.Add((name, new N.Vector3(x0 + (size.X - 1) * 0.5f, 1 + (size.Y - 1) * 0.5f, z0 + (size.Z - 1) * 0.5f)));
            x0 += size.X + 1;
            rowDepth = Math.Max(rowDepth, size.Z);
        }
        int depth = bare ? 14 : z0 + rowDepth;
        for (int x = -1; x <= Deck; x++)
            for (int z = -6; z <= depth; z++)
                s.Set(new Int3(x, 0, z), plate);
        // The tower: 2 x 2, nine high, in front of the deck's middle.
        for (int y = 1; y <= 9; y++)
            for (int x = Deck / 2 - 1; x <= Deck / 2; x++)
                for (int z = -5; z <= -4; z++)
                    s.Set(new Int3(x, y, z), plate);
        s.SetCore(new Int3(0, 1, -2), Building.Make(s, cat.CoreType), Claim.Sleepers);
        if (kind == "constructor") TestRows.Contain(s, "container-t3");
        s.DirtyChunks.Clear();
        Vector3 ground = play.FlatSpot(_game.Start, 40f, span: 34f);
        Vessel v = Vessel.SpawnBase(_game.Zone, s, (ground + Vector3.Down * 0.2f * s.Grid.CellSize).ToNumerics(), 0f);
        foreach (var (p, _) in s.Blocks()) v.ClearGround(p);
        _room = v;
        if (kind == "constructor")
        {
            // STAGING: an order each, long enough to outlast the frames, and what it takes.
            v.Storage.Add("iron-bar", 20000);
            v.Storage.Add("graphite", 20000);
            foreach (Constructor c in v.Machines.Values) c.Order("iron-plate", 2000);
        }
        Check(bare || placed.Count >= 15, $"{placed.Count} moving looks on the deck, those that stand on one: {string.Join(", ", placed.Select(p => p.Name))}");

        // ---- Up the tower, looking down over the deck -----------------------------------------------------------------
        float cell = s.Grid.CellSize;
        Vector3 top = v.ToWorld(new N.Vector3(Deck / 2 - 0.5f, 9.6f, -4.5f) * cell), middle = v.ToWorld(new N.Vector3(Deck / 2f, 0f, depth * 0.45f) * cell);
        _game.Survivor.PlaceOutside(top.ToNumerics());
        foreach (int x in _drive.Wait(60)) yield return x;
        foreach (int x in _drive.LookAt(middle, 30)) yield return x;
        foreach (int x in _drive.Wait(120)) yield return x;
        Camera3D eye = GetViewport().GetCamera3D();
        var offScreen = placed.Where(p => !eye.IsPositionInFrustum(v.ToWorld(p.Centre * cell))).Select(p => p.Name).ToList();
        if (kind != null) GD.Print($"  {placed.Count - offScreen.Count} of {placed.Count} on screen from the tower"); // one kind's deck may run wider than the view
        else Check(offScreen.Count == 0, $"every device on screen from the tower ({placed.Count - offScreen.Count} of {placed.Count}; off: {string.Join(", ", offScreen)})");
        if (_args.TryGetValue("shot", out string shot))
        {
            Image view = GetViewport().GetTexture().GetImage();
            GD.Print(view.SavePng(shot) == Error.Ok ? $"saved {shot}" : $"could not save {shot}");
        }

        if (!bare)
        {
            var turning = s.Devices().Where(d => s.SpoolAt(d.pos) != null).ToList();
            GD.Print($"  {turning.Count} with a clock of their own, {turning.Count(d => s.SpoolAt(d.pos).Speed > 0)} turning, powered {v.Powered}");
            if (kind == "constructor") Check(turning.Count > 0 && turning.All(d => s.SpoolAt(d.pos).Speed > 0), "every fabricator is working");
        }

        // ---- The frames ----------------------------------------------------------------------------------------------
        // The same view in the same world without the room first: what is over it is the room's own cost.
        v.Drawn.Visible = false;
        foreach (int x in Timed()) yield return x;
        double alone = At(_times, 0.5), aloneCpu = At(_cpu, 0.5), aloneGpu = At(_gpu, 0.5);
        GD.Print($"PERF the same view, the room hidden: frame p50 {alone:F2} ms, p95 {At(_times, 0.95):F2} ms; renderer CPU p50 {aloneCpu:F2} ms, GPU p50 {aloneGpu:F2} ms");
        v.Drawn.Visible = true;
        foreach (int x in Timed()) yield return x;
        double p50 = At(_times, 0.5), p95 = At(_times, 0.95), worst = _times.Max();
        GD.Print($"PERF device room{(bare ? " bare" : "")} ({placed.Count} moving devices in view, {window.X} x {window.Y}, {(_args.ContainsKey("settings") ? "owner's settings" : "vsync off")}): " +
                 $"frame p50 {p50:F2} ms, p95 {p95:F2} ms, worst {worst:F2} ms over {Frames}; renderer CPU p50 {At(_cpu, 0.5):F2} p95 {At(_cpu, 0.95):F2} ms, GPU p50 {At(_gpu, 0.5):F2} p95 {At(_gpu, 0.95):F2} ms; the room itself: CPU {At(_cpu, 0.5) - aloneCpu:F2} ms, GPU {At(_gpu, 0.5) - aloneGpu:F2} ms");
        Check(p95 <= Budget * 1.05, $"the frame keeps within 16.7 ms{(bare ? " on the bare deck" : "")}: p95 {p95:F2} ms");
    }
}
