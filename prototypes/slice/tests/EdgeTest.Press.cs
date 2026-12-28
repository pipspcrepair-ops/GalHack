using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>A big craft pressed at a wall as it turns: the wall stops it, and no tick is stopped for the asking.</summary>
public partial class EdgeTest
{
    /// <summary>Three stock Frigates grown together side by side, their legs off: some 9,000 blocks, 66 m wide.</summary>
    Structure Abreast()
    {
        Structure Frigate() => TestRows.Ours(Blueprint.Load(System.IO.File.ReadAllText(GameData.Own("data/blueprints/frigate.gbp")), Zone.Data.Catalogue, out _));
        Structure one = Frigate(), all = Frigate();
        var (lo, hi) = one.Bounds();
        foreach (int side in new[] { -1, 1 })
            foreach (var (at, block) in one.Blocks().ToList())
                if (!one.TypeOf(block).IsCore) all.Set(at + Int3.UnitX * (side * (hi.X - lo.X + 1)), block);
        Bare(all);
        all.Name = "Three Frigates abreast";
        return all;
    }

    IEnumerable<int> Pressed()
    {
        Structure plan = Abreast();
        float c = plan.Grid.CellSize;
        // How far it reaches toward the wall, turned so far from facing it: it is stood where it reaches the least, and turned on from there it is pressed at it.
        List<Vector2> columns = plan.Blocks().Select(b => new Vector2(b.pos.X, -b.pos.Z) * c).Distinct().ToList();
        float Toward(float a) => columns.Max(k => k.Y * MathF.Cos(a) + k.X * MathF.Sin(a)) + 0.75f * c;
        float least = Enumerable.Range(0, 180).Select(i => i * MathF.Tau / 180f).MinBy(Toward), off = Toward(least) + 0.5f, on = Toward(least + 0.7f) > Toward(least - 0.7f) ? 1f : -1f;
        float reach = columns.Max(k => k.Length()) + 2f;
        Vector3 at = Play.FlatSpot(_game.Start, 260f, 0, span: 40f), way = Vector3.Forward.Rotated(Vector3.Up, 0.9f), start = way.Rotated(Vector3.Up, least);
        foreach (int x in StandAt(_game, at + Vector3.Right * (reach + 8f))) yield return x;
        Playthrough.Clearing(Zone, at, reach + 6f);
        float top = High(at, reach + 2f) + 1.5f;
        Vessel deck = Deck(at, top, 9, 5, HeadingOf(way) + 0.8f), v = null;
        foreach (int x in OnDeck(plan, at, top, start, s => v = s)) yield return x;
        var wall = new Structure(Zone.Data.Catalogue) { Name = "Wall", Mode = CoreMode.Base };
        for (int x = -48; x <= 48; x++)
            for (int y = -3; y <= 16; y++)
                for (int z = -1; z <= 0; z++) wall.Set(new Int3(x, y, z), Building.Make(wall, Zone.Data.Catalogue.Type("iron-plated")));
        wall.SetCore(new Int3(0, -3, -2), Building.Make(wall, Zone.Data.Catalogue.CoreType), GalHack.Claims.Claim.Sleepers);
        wall.DirtyChunks.Clear();
        Vector3 face = at + way * off;
        Vessel stands = Vessel.SpawnBase(Zone, wall, ((face + way * 0.5f) with { Y = top }).ToNumerics(), HeadingOf(way));
        bool stood = Hang(v);
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        List<N.Vector3> corners = columns.SelectMany(k => new[] { (-0.5f, -0.5f), (0.5f, -0.5f), (-0.5f, 0.5f), (0.5f, 0.5f) }.Select(d => new N.Vector3(k.X + d.Item1 * c, 0f, -k.Y + d.Item2 * c))).Distinct().ToList();
        float In() => corners.Max(p => (v.Body.WorldPoint(p).ToGodot() - face).Dot(way));
        float before = In(), deepest = float.NegativeInfinity, from = MathX.Heading(v.Body.WorldRotation), swung = 0f;
        var steps = new List<double>();
        int held = 0;
        const int Ticks = 300;
        for (int i = 0; i < Ticks; i++)
        {
            Play.Drive.Pilot.Aim(v, way.Rotated(Vector3.Up, least + on * 1.2f), Vector3.Up);
            yield return 0;
            steps.Add(Zone.Host.LastStepMs);
            if (v.Body.Frame == deck.Body) held++;
            if (i % 5 == 0) deepest = MathF.Max(deepest, In());
            swung = MathF.Max(swung, MathF.Abs(MathX.WrapAngle(MathX.Heading(v.Body.WorldRotation) - from)));
        }
        foreach (int x in Picture("press")) yield return x;
        double median = steps.Order().ElementAt(Ticks / 2), worst = steps.Max();
        string said = $"{plan.Count} blocks, {v.HullShapes.ShapeCount} shapes; {-before:F2} m short of it at first, {deepest * 100f:F1} cm in at the most, turned {Mathf.RadToDeg(swung):F0} of {Mathf.RadToDeg(1.2f):F0} degrees, held {held} of {Ticks} ticks";
        if (before > 0f || deepest < -0.05f || !Before && (!stood || held < Ticks * 0.9f)) Fail($"SET-UP MISS: a big craft turned at a wall from over a deck never came to it, or began in it ({said})");
        else
        {
            Check(deepest < Touch && swung < 1.1f, $"a big craft turned at a wall stops at its face ({said})");
            Check(worst < 33.4, $"and pressed at it, it is asked where it would turn to with no tick stopped for it (the physics' longest step {worst:F1} ms, half of them under {median:F1}; {said})");
        }
        Gone(v);
        Zone.Remove(stands);
        Zone.Remove(deck);
        foreach (int x in Play.Drive.Wait(20)) yield return x;
    }

    IEnumerable<int> Picture(string name)
    {
        if (Arg("pics") is not { } folder || DisplayServer.GetName() == "headless") yield break;
        foreach (int x in Play.Drive.Wait(10)) yield return x;
        bool done = false;
        RenderingServer.FramePostDraw += Save;
        void Save()
        {
            RenderingServer.FramePostDraw -= Save;
            GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(folder, $"{name}.png"));
            done = true;
        }
        for (int i = 0; i < 30 && !done; i++) yield return 0;
    }
}
