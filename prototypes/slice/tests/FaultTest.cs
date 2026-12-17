using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using GalHack.Physics;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using Slice.Game;
using Slice.Places;
using Slice.Player;
using Slice.Surface;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// No fault is swallowed, and required collaborators are required (root-fix T1.4, slice 2; silent-failure audit R3 #10 to #12
/// and R4 #15 and #16). On a fresh start world:
/// <list type="bullet">
/// <item>a place whose layout throws, planted in the world's place builder, is reported through the one fault path (which
/// fails a run), its line naming the world and its seed and saying why;</item>
/// <item>a decorations library missing from its folder, and a physics rules file without its hover block, fail loudly;</item>
/// <item>a sleeper tool made without any one of its places, debris, sounds, effects, arms or build tool is refused.</item>
/// </list>
/// Each sets up its own situation directly. Fresh world every run.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/FaultTest.tscn
/// </summary>
public partial class FaultTest : Node
{
    Game.Game _game;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        Backstop.Limit(8);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        var drive = new Driver(_game);
        foreach (int x in drive.UntilPlaying(300)) yield return x;
        GD.Print($"world: {_game.World}");
        foreach (int x in PlantedLayoutFault()) yield return x;
        MissingData();
        ToolNeedsItsCollaborators();
    }

    /// <summary>A place whose layout throws, asked of the start world's place builder: its fault comes through the one path, once, with the world and its seed.</summary>
    IEnumerable<int> PlantedLayoutFault()
    {
        const string name = "planted-fault";
        var site = new PoiSite { Name = name, Lay = () => throw new InvalidOperationException("a layout planted to throw") };
        Plant(name);
        _game.Zone.Pois.Builds.Ask(site);
        GD.Print($"  (setup: a place whose layout throws, asked of {_game.Zone.Name}'s place builder)");
        for (int i = 0; i < 60 * 30 && Planted.Count == 0; i++) yield return 0;
        string line = Planted.FirstOrDefault() ?? "nothing reported in 30 s";
        Check(Planted.Count == 1 && line.Contains($"fault on {_game.Zone.Name}, seed {_game.Zone.Spec.Seed}:") && line.Contains("a layout planted to throw"),
            $"a place whose layout throws is reported through the one fault path (a FAIL in any run), once, naming its world and seed and why: {line}");
    }

    /// <summary>Shipped data that can't be read stops the game where it is read: a decorations library with nothing in its folder, a physics file without its hover block.</summary>
    void MissingData()
    {
        string empty = Path.GetFullPath(Path.Combine(OS.GetUserDataDir(), "fault-test-no-library"));
        Directory.CreateDirectory(empty);
        string why;
        try { _ = new Decor(empty); why = null; }
        catch (Exception e) when (e is IOException) { why = e.Message; }
        Check(why != null && why.Contains(empty) && Decor.Shared != null,
            $"a decorations library missing from its folder fails loudly, naming what is missing ({why ?? "no fault"}), and the shipped one is read");

        var file = JsonNode.Parse(File.ReadAllText(GameData.SharedPath("Physics", "physics.json")), documentOptions: new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true }).AsObject();
        file.Remove("hover");
        try { PhysicsRules.FromJson(file.ToJsonString()); why = null; }
        catch (InvalidDataException e) { why = e.Message; }
        Check(why != null && why.Contains("hover"), $"a physics rules file without its hover block fails loudly ({why ?? "read, the code's defaults standing in"})");
    }

    /// <summary>The tool made with its sleeper or its build tool left out: refused, naming the one missing; what it works with is its sleeper's world's.</summary>
    void ToolNeedsItsCollaborators()
    {
        Game.Game g = _game;
        var let = new List<string>();
        foreach ((Sleeper user, Slice.Construction.BuildTool builder, string name) in new[] { ((Sleeper)null, g.Builder, "user"), (g.Local, (Slice.Construction.BuildTool)null, "builder") })
        {
            try
            {
                _ = new SleeperTool(user, builder);
                let.Add($"made without its {name}");
            }
            catch (ArgumentNullException e) when (e.ParamName == name) { }
            catch (Exception e) { let.Add($"made without its {name}: {e.GetType().Name}, not naming it"); }
        }
        SurfaceZone w = g.Local.Body.Zone;
        Check(let.Count == 0 && g.Tool.Zone == w && g.Tool.Places == w.Places && g.Tool.Arms == w.Arms && g.Tool.Builder == g.Builder,
            $"a sleeper tool can't be made without its sleeper or build tool ({(let.Count == 0 ? "refused each time, naming it" : string.Join(", ", let))}); the game's tool works with its sleeper's world's places and arms");
    }
}
