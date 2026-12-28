using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A craft just set down is solid before anyone can touch it (T4.5), however much other collision its world still has to build: with big wrecks
/// lying a way off, put into the world a moment before and nowhere near done, the sleeper has a Skiff, an Outpost and a Frigate set down in front and walks straight
/// at each the tick it stands there. The walk ends against it, never inside a block of it.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/SolidFirstTest.tscn [-Extra '--seed=N','--type=K','--shots=dir'] [-Window]
/// </summary>
public partial class SolidFirstTest : FocusScene
{
    protected override double WatchdogMinutes => 12;

    /// <summary>How far off the wrecks lie, m, and how many chunks of collision they must still have to build as the craft is set down.</summary>
    const float Off = 260f;
    const int Behind = 120;

    Game.Game _game;
    SurfaceZone Zone => _game.Zone;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        Quiet(_game);
        Harness.Spare(_game, "the subject is the craft's collision, never the sleeper's body");
        _game.Mode = GameMode.Creative;
        foreach (int x in Harness.Noon(Zone)) yield return x;
        Structure Starter(string name) => TestRows.Ours(_game.Menu.Root.Blueprints.Library.Starters.FirstOrDefault(e => e.Name == name)?.Plan ?? throw new InvalidOperationException($"SET-UP MISS: no stock {name}"));
        foreach (int x in WalksAt(TestRows.Ours(_game.StarterPlan), 50f)) yield return x;
        foreach (int x in WalksAt(Starter("Outpost"), 90f)) yield return x;
        foreach (int x in WalksAt(Starter("Frigate"), 160f)) yield return x;
        GD.Print($"  (a tick's collision took {Zone.ShapesWorstTickMs:F1} ms at most, {Zone.ShapesWorstChunksMs:F1} without a whole structure's put in)");
    }

    IEnumerable<int> WalksAt(Structure plan, float from)
    {
        var (lo, hi) = plan.Bounds();
        float radius = 0.5f * new Vector2(hi.X - lo.X + 1, hi.Z - lo.Z + 1).Length() * plan.Grid.CellSize;
        Vector3 site = Play.FlatSpot(_game.Start, from, span: 2f * radius + 8f), stand = site + Vector3.Back * (radius + 3f);
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(stand.X, stand.Z) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in Play.Drive.UntilSettled(20)) yield return x;
        (_game.Survivor.Yaw, _game.Survivor.Pitch) = (0f, 0f);
        foreach (int x in Play.Drive.Wait(20)) yield return x;

        // STAGING: two wide wrecks a way off, their collision to be built a chunk a tick, as a crash site's on its way in is.
        var wrecks = new List<Vessel>();
        for (int k = 0; k < 2; k++)
        {
            var slab = new Structure(Zone.Data.Catalogue) { Name = "Wide Wreck", Mode = CoreMode.Base };
            Block plate = Building.Make(slab, Zone.Data.Catalogue.Type("iron-plated"));
            for (int x = 0; x < 160; x++)
                for (int z = 0; z < 112; z++) slab.Set(new Int3(x, 0, z), plate);
            Vector3 lies = site + new Vector3(Off * (k == 0 ? 1f : -1f), 0f, Off);
            wrecks.Add(Vessel.SpawnGroundWreck(Zone, slab, (Zone.Grounds.NaturalAt(lies.X, lies.Z) + Vector3.Up * 20f).ToNumerics(), N.Quaternion.Identity));
        }
        var job = _game.Builder.PlaceWhole(plan);
        for (int t = 0; t < 900 && !job.Done; t++) yield return 0;
        if (job.Vessel is not { } v) throw new InvalidOperationException($"SET-UP MISS: PLACE took none of the {plan.Name} at {site}: {job.Why}");
        int others = wrecks.Sum(w => w.PendingShapes), own = v.PendingShapes;
        if (others < Behind) throw new InvalidOperationException($"SET-UP MISS: only {others} chunks of the wrecks' collision left to build as the {plan.Name} is set down");

        // Straight at the block nearest the sleeper's chest, W held, from the tick it stands there.
        Vector3 chest = _game.Survivor.WorldFeet + Vector3.Up;
        Vector3 aim = v.Structure.Cells().Select(c => v.ToWorld(StructureBridge.CellCenter(v.Structure, c.pos))).Where(p => MathF.Abs(p.Y - chest.Y) < 0.6f).DefaultIfEmpty(site).MinBy(p => p.DistanceTo(chest));
        float started = aim.DistanceTo(chest), nearest = started;
        int solidAt = own == 0 ? 0 : -1;
        var stood = new List<(int Tick, N.Vector3[] At)>(); // (knees, chest and head, in the craft's own frame)
        for (int t = 1; t <= 420; t++)
        {
            Play.Drive.Face(aim with { Y = _game.Survivor.WorldEye().Y });
            _game.Controls.Hold(Key.W);
            yield return 0;
            if (solidAt < 0 && v.PendingShapes == 0) solidAt = t;
            Vector3 feet = _game.Survivor.WorldFeet;
            nearest = MathF.Min(nearest, aim.DistanceTo(feet + Vector3.Up));
            stood.Add((t, new[] { 0.4f, 1f, 1.5f }.Select(up => v.Body.FromWorld((feet + Vector3.Up * up).ToNumerics())).ToArray()));
            if (t == 150 && Arg("shots") is { } dir && DisplayServer.GetName() != "headless")
            {
                Vector3 eye = feet + new Vector3(radius + 6f, 5f, 4f);
                _game.FixedCamera = new Transform3D(Basis.LookingAt((feet + Vector3.Up - eye).Normalized(), Vector3.Up), eye);
                foreach (int x in Play.Drive.Wait(4)) yield return x;
                System.IO.Directory.CreateDirectory(dir);
                GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(dir, $"solid-{plan.Name.Replace(' ', '-')}.png"));
                _game.FixedCamera = null;
            }
        }
        _game.Controls.ReleaseAll();
        // Where they went, held against its collision once that is all in: what they stood in on the way was drawn and not solid.
        for (int t = 0; t < 1800 && v.PendingShapes > 0; t++) yield return 0;
        if (v.PendingShapes > 0) throw new InvalidOperationException($"SET-UP MISS: the {plan.Name}'s collision was never all in ({v.PendingShapes} chunks to come)");
        yield return 0;
        yield return 0;
        var space = Zone.GetWorld3D().DirectSpaceState;
        string In(N.Vector3 local)
        {
            var q = new PhysicsPointQueryParameters3D { Position = v.ToWorld(local), CollisionMask = GalHack.Physics.Layers.Hull };
            if (!space.IntersectPoint(q, 8).Any(h => h["collider"].AsGodotObject() == v.Binding.Collider)) return null;
            Int3 cell = StructureBridge.CellAt(v.Structure, local);
            return v.Structure.Has(cell) ? $"{v.Structure.TypeOf(v.Structure.Get(cell)).Id} at {cell}" : $"its hull at {local:F1}";
        }
        var caught = stood.Select(s => (s.Tick, In: s.At.Select(In).FirstOrDefault(w => w != null))).Where(s => s.In != null).ToList();
        int inside = caught.Count, first = inside > 0 ? caught[0].Tick : -1;
        string met = inside > 0 ? caught[0].In : "nothing";
        Check(nearest < started - 1f && inside == 0,
            $"walked straight at the tick it is set down, with {others} chunks of other collision still to build, a {plan.Name} is solid: the sleeper comes up to it and never stands inside a block of it " +
            $"({started:F1} m off at first, {nearest:F1} at the nearest; {inside} ticks inside, the first {first} in {met}; its own {own} chunks all in by tick {solidAt})");
        foreach (Vessel w in wrecks) Zone.Remove(w);
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(stand.X, stand.Z) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        Zone.Remove(v);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
    }
}
