using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PlanetSurface.Poi;
using Slice.Player;
using Slice.Start;
using Slice.Vessels;
using Wildlife;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The bunker's pictures (--shots=DIR, in a window): each room from a standing eye, its bunks and table with bodies in them, its mound and
/// panels from outside near and far, and all of it with its roof off from above, its bow up as its plan is drawn.
/// </summary>
public partial class BunkerTest
{
    static readonly string Pictures = Arg("shots");

    IEnumerable<int> Shots()
    {
        if (Pictures == null) yield break;
        Directory.CreateDirectory(Pictures);
        Bunker b = Game.Bunker;
        Game.Visor.Visible = false;
        IEnumerable<int> Snap(string name, Vector3 eye, Vector3 look, Vector3? up = null, int settle = 40)
        {
            Game.FixedCamera = new Transform3D(Basis.LookingAt(look - eye, up ?? Vector3.Up), eye);
            foreach (int x in Play.Drive.Wait(settle)) yield return x;
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(Pictures, $"{name}.png"));
            GD.Print($"SHOT {name}: {Game.World}");
        }
        void Seen(bool seen) { foreach (Node3D part in Game.Figure.GetChildren().OfType<Node3D>()) part.Visible = seen; } // (the figure's own flag is the game's each frame)
        IEnumerable<int> In(string name, Vector3 eye, Vector3 look) => Snap(name, b.At(eye), b.At(look));

        foreach (int x in OutOf(Game.PodOf(Game.Local))) yield return x;
        const float Eye = BuriedPlan.Floor + 1.62f;
        float pod = BuriedPlan.Pods[2];
        Seen(false);
        foreach (int x in In("1-from-the-pod", new(pod, Eye, 1.1f), new(-0.5f, 1.2f, -4f))) yield return x;
        Seen(true);
        foreach (int x in In("2-pod-room", new(3.2f, Eye, -2.2f), new(-1.8f, 2.1f, 1.4f))) yield return x;
        // Up the stairs through the way out's door, open as the sleeper stands at it.
        foreach (int x in Play.Drive.WalkTo(b.BeforeDoor, 0.2f, 12f, sprint: false, dig: false, hop: false)) yield return x;
        foreach (int x in Play.Drive.Wait(60)) yield return x;
        Seen(false);
        foreach (int x in In("11-stairs", new(-0.5f, Eye, -0.9f), new(-0.5f, 1.7f, -5f))) yield return x;
        Seen(true);
        // Through each side door, stood back from it as it opens for the sleeper.
        foreach (var (name, side) in new[] { ("3-into-the-generator-room", -1f), ("4-into-the-bunk-room", 1f) })
        {
            foreach (int x in Play.Drive.WalkTo(b.At(new Vector3(side * 2.3f, BuriedPlan.Floor, -1.5f)), 0.2f, 12f, sprint: false, dig: false, hop: false)) yield return x;
            foreach (int x in Play.Drive.Wait(60)) yield return x;
            Seen(false);
            foreach (int x in In(name, new(side * 1.4f, Eye, -1.6f), new(side * 6.8f, 1.1f, -0.4f))) yield return x;
            Seen(true);
        }
        foreach (int x in In("5-generator-room", new(-4.8f, Eye, -2.2f), new(-7.6f, 2.1f, 0.6f))) yield return x;
        foreach (int x in In("6-capacitor", new(-5.6f, Eye, 2.2f), new(-7.1f, 1.9f, -1.6f))) yield return x;
        foreach (int x in In("7-bunk-room", new(4.8f, Eye, -2.2f), new(7.4f, 2.1f, 0.6f))) yield return x;
        // Each ceiling from the floor straight under its middle, the stairs' from their landing.
        Seen(false);
        foreach (var (name, mid) in BuriedPlan.Rooms.Select(r => ($"18-ceiling-x{r.X0}", new Vector3((r.X0 + r.X1) * 0.5f, 0.6f, (r.Z0 + r.Z1) * 0.5f)))
            .Append(("19-ceiling-stairs", new Vector3(BuriedPlan.WellMid, 0.6f, BuriedPlan.StepZ(0)))))
            foreach (int x in Snap(name, b.At(mid), b.At(mid + Vector3.Up), b.At(mid + Vector3.Forward) - b.At(mid))) yield return x;
        Seen(true);
        foreach (int x in In("8-bunk-room-table", new(7.2f, Eye, -2.2f), new(5.5f, 1.0f, 1.4f))) yield return x;

        // A grown body on a seat at the table, and one on each of two bunks, as the checks place them.
        Structure s = Ruin.Structure;
        var bodies = SeatedTest.Bodies(Rolled).Where(o => string.IsNullOrEmpty(o.Figure.Folk?.Tail)).OrderBy(o => MathF.Abs(o.Figure.Height - 1.75f)).Take(3).ToList();
        var views = new List<PersonView>();
        PersonView Put(Sitter who, Transform3D place)
        {
            var view = new PersonView();
            Ruin.Drawn.AddChild(view);
            view.Build(who.Rig, byPiece: true);
            view.Sync();
            view.Transform = place;
            views.Add(view);
            return view;
        }
        Sitter sits = Sitter.Of(bodies[0]);
        var (seat, block) = s.Blocks().First(q => s.TypeOf(q.block).Function == "seat");
        var sat = SeatedTest.Seat(s, seat, block, sits, $"{bodies[0].Id} for the picture");
        Put(sits, sat.place);
        var beds = s.Blocks().Where(q => s.TypeOf(q.block).Function == "bed").OrderBy(q => q.pos.Z).ThenBy(q => q.pos.Y).ToList();
        foreach (var (bed, body) in new[] { (beds[0], bodies[1]), (beds[3], bodies[2]) })
        {
            Sitter lies = Sitter.Of(body);
            Put(lies, Lain(s, bed.pos, bed.block, lies).Place);
        }
        foreach (int x in In("9-bunks-and-table-with-bodies", new(5.3f, Eye + 0.2f, -2.2f), new(7.4f, 1.1f, 0.9f))) yield return x;
        foreach (int x in In("10-bunks-with-bodies", new(5.4f, Eye, 0.4f), new(8f, 1.5f, -0.6f))) yield return x;
        foreach (PersonView v in views) v.QueueFree();
        Game.FixedCamera = null;

        // Out by its stairs, then the mound and its panels from outside.
        Game.FixedCamera = null;
        foreach (int x in Play.Drive.ClimbOut(b)) yield return x;
        foreach (int x in Harness.Noon(Game.Zone)) yield return x;
        for (int i = 0; i < 1800 && !Game.Zone.Streamer.ReadyAround(b.Outside, 1, true); i++) yield return 0;
        Vector3 Ground(float x, float z) { Vector3 p = b.At(new Vector3(x, 0f, z)); return Game.Zone.Grounds.NaturalAt(p.X, p.Z); }
        Vector3 panels = b.At(new Vector3(BuriedPlan.Pole.X, 9f, BuriedPlan.Pole.Z));
        foreach (var (name, x0, z0, up) in new[] { ("12-mound-from-the-way-out", 7f, -19f, 2.2f), ("13-mound-from-behind", -20f, 14f, 3.5f), ("14-from-100-m", -62f, -78f, 6f) })
            foreach (int x in Snap(name, Ground(x0, z0) + Vector3.Up * up, panels - Vector3.Up * 1.5f, settle: 120)) yield return x;
        foreach (int x in Snap("15-under-the-panels", Ground(-11.5f, -3.4f) + Vector3.Up * 1.62f, panels, settle: 60)) yield return x;

        // All of it again with no roof, high in the open by day, seen from over it: what its plan shows.
        string open = string.Join("\n", GalHack.Structures.Blueprint.Save(s).Split('\n').Where(l => !l.StartsWith("block ") || l.Split(' ', StringSplitOptions.RemoveEmptyEntries)[2].Split("..") is var y && int.Parse(y[^1]) < BuriedPlan.RoomTop && !l.Contains(" light")
            && int.Parse(l.Split(' ', StringSplitOptions.RemoveEmptyEntries)[3].Split("..")[0]) >= BuriedPlan.WellZ - 3));
        Structure roofless = GalHack.Structures.Blueprint.Load(open, s.Catalogue, out var errors);
        foreach (string e in errors.Take(3)) GD.Print($"  (roofless: {e})");
        if (roofless == null) yield break;
        Vessel shown = Vessel.SpawnBase(Game.Zone, TestRows.Ours(roofless), (b.Outside + Vector3.Up * 60f).ToNumerics(), 0f);
        foreach (int x in Play.Drive.Wait(60)) yield return x;
        Vector3 Over(float x, float y, float z) => shown.ToWorld(new System.Numerics.Vector3(x, y, z));
        foreach (int x in Snap("16-roof-off", Over(0f, 19f, -1.2f), Over(0f, 0f, -1.2f), Over(0f, 0f, -1f) - Over(0f, 0f, 0f))) yield return x;
        foreach (int x in Snap("17-roof-off-quarter", Over(9f, 14f, -13f), Over(0f, 0.5f, 0f))) yield return x;
        Game.FixedCamera = null;
    }
}
