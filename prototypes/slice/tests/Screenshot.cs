using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Slice.Game;

namespace Slice.Tests;

/// <summary>
/// Renders one moment of the slice to a PNG. Run windowed, not headless:
///   godot --path prototypes/slice res://tests/Screenshot.tscn -- --view=NAME --out=FILE.png
/// Views are staged by <see cref="Staging"/>, through the game's own controls wherever they can be.
/// </summary>
public partial class Screenshot : Node
{
    const double TimeoutSeconds = 1200;
    /// <summary>How long, wall-clock seconds, a shot may wait for the window to draw its frames.</summary>
    const double DrawSeconds = 60;

    Game.Game _game;
    string _out = "screenshot.png", _view = "pod";
    readonly Dictionary<string, string> _args = new();
    IEnumerator<int> _script;
    double _elapsed;
    bool _capturing, _quitting;
    ulong _captureSince;
    Staging _staging;
    string _pending;

    /// <summary>
    /// A fresh world of the kind asked for (--type and the rest), rolled again until it has what a shot needs:
    /// rings (--ringed=1), or its star's class (--star=yellow, a sunlike star's white light). Printed, for an A/B on the same seed.
    /// </summary>
    static WorldChoice Rolled(string[] args, Func<WorldChoice, bool> fits, string what)
    {
        for (int i = 0; i < 4096; i++)
        {
            WorldChoice w = WorldChoice.FromArgs(args, WorldChoice.Fresh("random"));
            if (!fits(w)) continue;
            GD.Print($"screenshot: rolled {w} for {what}");
            return w;
        }
        throw new InvalidOperationException($"no world with {what} in 4,096 rolls");
    }

    public override void _Ready()
    {
        // A wall-clock limit as well: a hung run ends itself, even with the game's clock stopped.
        GalHack.Testing.Backstop.Limit((TimeoutSeconds + 300) / 60.0);
        ProcessPhysicsPriority = 100; // after the game's tick, so what it sets is read on the next one
        ProcessMode = ProcessModeEnum.Always; // a view runs on while the escape menu stops the world
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            int eq = arg.IndexOf('=');
            if (arg.StartsWith("--") && eq > 2) _args[arg[2..eq]] = arg[(eq + 1)..];
        }
        if (_args.TryGetValue("out", out string o)) _out = o;
        if (_args.GetValueOrDefault("rounded", "1") == "0") PoiGenerator.Gen.Underground.Rounded = false; // the old look, for a shot against it
        if (_args.TryGetValue("view", out string v)) _view = v;
        // A shot waits for drawn frames, and a headless run draws none: it would sit there until the watchdog.
        if (DisplayServer.GetName() == "headless")
        {
            GD.PrintErr($"screenshot '{_view}': a headless run draws no frames to save; run it in a window (no --headless)");
            Quit(1);
            return;
        }
        if (_view == "city" || _view == "facades" && _args.ContainsKey("city")) PlanetSurface.Infra.CityPlan.Force = true; // a city on any lived-in world
        if (_view == "craters" && _args.GetValueOrDefault("pick", "gz") == "gz") { PlanetSurface.Infra.CityPlan.Force = true; PoiGenerator.Gen.StrikePlan.Force = "capital"; } // a city for the war to hit, and its first strike on it
        if (_view == "corescan") CoreScanStage.ForceCoreFamily(); // a place that keeps a core, near the start
        if (_view == "hulk") HulkTest.Force(_args.TryGetValue("variant", out string hv) ? int.Parse(hv) : null); // a crashed freighter down near the start
        // A city and a hulk among the stops (--hulk poses the hulk as ZFightTest's seed does: its world, place for place).
        if (_view is "zfight" or "zshots") { PlanetSurface.Infra.CityPlan.Force = true; HulkTest.Force(_args.TryGetValue("hulk", out string zv) ? int.Parse(zv) : null); }
        if (_view == "placesurf")
        {
            // The place surfaces proof: a city to frame, and an alien place set down near the start.
            PlanetSurface.Infra.CityPlan.Force = true;
            PlanetSurface.Poi.PoiSiting.ForceFamily = _args.GetValueOrDefault("force", "alien_cathedral");
        }
        // A place of a family near the landing, and who is in it (--force-family or --force, --force-occupant=Keepers).
        if (_args.GetValueOrDefault("who", "") == "crawler") Wildlife.PoiFauna.StageBig = true; // STAGING: a big crawler among the small ones
        if (_args.TryGetValue("force-family", out string ff) || _args.TryGetValue("force", out ff)) PlanetSurface.Poi.PoiSiting.ForceFamily = ff;
        if (_args.TryGetValue("force-occupant", out string fo) && Enum.TryParse(fo, true, out PoiGenerator.Gen.Occupant who))
        {
            PlanetSurface.Poi.PoiSiting.ForceOccupancy = new PoiGenerator.Gen.OccupancyRoll(who);
            PlanetSurface.Poi.PoiSiting.ForceState = PoiGenerator.Gen.PoiState.Abandoned;
        }
        // The forced place in a state of its own (--force-state=active: still powered, its lamps lit).
        if (_args.TryGetValue("force-state", out string fs) && Enum.TryParse(fs, true, out PoiGenerator.Gen.PoiState forcedState)) PlanetSurface.Poi.PoiSiting.ForceState = forcedState;
        string[] cmd = OS.GetCmdlineUserArgs();
        WorldChoice world = WorldChoice.FromArgs(cmd, WorldChoice.Tested);
        if (Array.IndexOf(cmd, "--ringed=1") >= 0) world = Rolled(cmd, w => w.Spec().Has(Planets.Gen.Modifier.RingedSky), "rings");
        // The same world under another star (--force-star=Orange), as planet-surface's shots take it.
        if (_args.TryGetValue("force-star", out string forced)) world = world with { Star = Enum.Parse<GalHack.Stars.StarKind>(forced, true) };
        if (_args.TryGetValue("star", out string star))
            world = Rolled(cmd, w => w.Spec().Star.ToString().Equals(star, StringComparison.OrdinalIgnoreCase), $"a {star} star");
        _game = new Game.Game { Interactive = false, SkipIntro = true, SettingsPath = _args.GetValueOrDefault("settings"), World = world };
        AddChild(_game);
        // --nan=DIR: any view's frames probed for NaN and Inf pixels (NANPIXEL lines), the first frames with any saved there.
        if (_args.TryGetValue("nan", out string nanDir))
        {
            System.IO.Directory.CreateDirectory(nanDir);
            NanWatch watch = NanProbe.Watch(_game);
            watch.OnBad = b =>
            {
                if (watch.Seen.Count > 12 && watch.Seen.Count % 200 != 0) return;
                string file = System.IO.Path.Combine(nanDir, $"nan-f{b.Frame}.png");
                GetViewport().GetTexture().GetImage().SavePng(file);
                GD.Print($"NANPIXEL saved {file}");
            };
        }
        _staging = new Staging(_game, _args) { TakeShot = file => _pending = file };
        _script = _staging.Run(_view).GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_quitting || _script == null) return;
        if (_capturing)
        {
            // The game clock's limit is not counted while a shot waits on the window: this one is.
            if (Time.GetTicksMsec() - _captureSince > DrawSeconds * 1000)
            {
                GD.PrintErr($"screenshot '{_view}': the window drew no frame in {DrawSeconds:0} s, so the shot could not be taken");
                Quit(1);
            }
            return;
        }
        if (_pending != null)
        {
            Middle(_pending);
            return;
        }
        if ((_elapsed += delta) > TimeoutSeconds)
        {
            GD.PrintErr($"screenshot '{_view}' timed out");
            Quit(1);
            return;
        }
        bool more;
        try { more = _script.MoveNext(); }
        catch (Exception e)
        {
            GD.PrintErr($"screenshot '{_view}' failed: {e}");
            Quit(1);
            return;
        }
        if (!more) Capture();
    }

    void Quit(int code)
    {
        _quitting = true;
        Wildlife.Shutdown.Quit(this, code);
    }

    /// <summary>A shot starts: a minimised window draws nothing, so it is brought back first.</summary>
    void BeginShot()
    {
        _capturing = true;
        _captureSince = Time.GetTicksMsec();
        if (DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Minimized) DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
    }

    /// <summary>A shot part way through a view: saved, and the view goes on.</summary>
    async void Middle(string file)
    {
        BeginShot();
        _pending = null;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Image image = GetViewport().GetTexture().GetImage();
        GD.Print(image.SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
        _capturing = false;
        _staging.Snapping = false;
    }

    async void Capture()
    {
        BeginShot();
        // Two drawn frames, so the last placement and every screen redraw are in the image.
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Image image = GetViewport().GetTexture().GetImage();
        Error err = image.SavePng(_out);
        GD.Print(err == Error.Ok ? $"saved {_out}" : $"could not save {_out}: {err}");
        Quit(err == Error.Ok && _staging.Faults == 0 ? 0 : 1);
    }
}
