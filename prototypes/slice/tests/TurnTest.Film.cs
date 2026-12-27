using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using ShipHandling.Handling;
using Slice.Ui;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

public partial class TurnTest
{
    /// <summary>
    /// --film=FOLDER, with -Window (and --plan=file.gbp for a craft of one's own): half a turn by hand, the stick held over and let go where
    /// what it still carries on ends on the heading, a frame in two kept, from outside (out-NNN.png) and from the chair (in-NNN.png); then
    /// what its CORE tab says of its turn (core.png), and the BLUEPRINTS tab of its first ship's (blueprint.png).
    /// </summary>
    IEnumerable<int> Film(Structure plan, string dir)
    {
        Directory.CreateDirectory(dir);
        void Keep(string name) => GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
        Vessel v = null;
        foreach (int x in Up(plan, up => v = up)) yield return x;
        if (!_game.Survivor.Sit(v)) throw new InvalidOperationException($"SET-UP MISS: no sitting in the {v.Name}");
        // What it turns on once let go, by its own figures: it slows as evenly as it gathered.
        float on = 0.5f * v.Stats.TurnRate * v.Stats.GatherTime, end = 0f;
        foreach (bool outside in new[] { true, false })
        {
            Vector3 at = v.Body.InParentPosition.ToGodot(), eye = at + new Vector3(95f, 60f, 95f);
            _game.FixedCamera = outside ? new Transform3D(Basis.LookingAt((at - eye).Normalized(), Vector3.Up), eye) : null;
            for (int i = 0; i < 90; i++) { Hang(v); Play.Drive.Pilot.Stick(Vector2.Zero); yield return 0; }
            float turned = 0f, held = 0f;
            N.Vector3 was = N.Vector3.Transform(-N.Vector3.UnitZ, v.Body.InParentRotation);
            int let = -1;
            for (int t = 0; t < 420 && (let < 0 || t < let + 150); t++)
            {
                bool over = t >= 30 && let < 0;
                if (over && turned >= 180f - on) { let = t; held = turned; over = false; }
                Hang(v);
                Play.Drive.Pilot.Stick(over ? Vector2.Left : Vector2.Zero); // (as the mouse holds it, never the seated sleeper's own hands passed over)
                yield return 0;
                N.Vector3 nose = N.Vector3.Transform(-N.Vector3.UnitZ, v.Body.InParentRotation);
                turned += Mathf.RadToDeg(nose.ToGodot().AngleTo(was.ToGodot()));
                was = nose;
                if (t % 2 == 0) Keep($"{(outside ? "out" : "in")}-{t / 2:D3}");
            }
            end = turned;
            GD.Print($"  (filmed from {(outside ? "outside" : "the chair")}: over from frame 15, let go at frame {let / 2} after {(let - 30) / 60f:F1} s and {held:F0}°, and came to rest at {turned:F0}°)");
        }
        foreach (int x in Play.OpenMenu(MenuTab.Core)) { Hang(v); yield return x; }
        _game.Menu.Root.Core.Structure.ShowNumbers = true;
        for (int i = 0; i < 20; i++) { Hang(v); yield return 0; }
        Keep("core");
        _game.Menu.Root.Core.Structure.ShowNumbers = false;
        foreach (int x in Play.CloseMenu()) { Hang(v); yield return x; }
        foreach (int x in Play.OpenMenu(MenuTab.Blueprints)) { Hang(v); yield return x; }
        foreach (int x in Play.Drive.ClickWidget("bp:entry:0")) { Hang(v); yield return x; }
        for (int i = 0; i < 20; i++) { Hang(v); yield return 0; }
        Keep("blueprint");
        foreach (int x in Play.CloseMenu()) { Hang(v); yield return x; }
        Check(MathF.Abs(end - 180f) < 8f, $"half a turn by hand, let go {on:F0}° short as its console's figures say, ends half way round ({end:F0}°)");
        _game.Survivor.StandUp();
    }
}
