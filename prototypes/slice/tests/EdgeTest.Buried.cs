using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

public partial class EdgeTest
{
    /// <summary>
    /// What breaks loose over a base's buried roof: all over its floor, up to the top of the one post that stands out of the ground, is inside it, so what falls there is the base's, and it
    /// is the ground it falls on. It lies on that as what falls beside the base does, and nothing has to be put back.
    /// </summary>
    IEnumerable<int> OverBuried()
    {
        Catalogue cat = Zone.Data.Catalogue;
        const int Wide = 5, Deep = 8, Tall = 5; // (deeper than anything falls in the second it is looked ahead for)
        Vector3 at = Play.FlatSpot(_game.Start, 90f, Rolled.Next(6), span: 2f * Wide + 24f);
        foreach (int x in StandAt(_game, at + Vector3.Right * (Wide + 14f))) yield return x;
        Playthrough.Clearing(Zone, at, Wide + 14f);
        var plan = new Structure(cat) { Name = "Buried base", Mode = CoreMode.Base };
        for (int x = -Wide; x <= Wide; x++)
            for (int z = -Wide; z <= Wide; z++) plan.Set(new Int3(x, 0, z), Building.Make(plan, cat.Type("iron-plated")));
        for (int y = 1; y <= Deep + Tall; y++) plan.Set(new Int3(-Wide, y, -Wide), Building.Make(plan, cat.Type("iron-plated")));
        plan.SetCore(new Int3(Wide, 1, Wide), Building.Make(plan, cat.CoreType), GalHack.Claims.Claim.Sleepers);
        plan.DirtyChunks.Clear();
        float cell = plan.Grid.CellSize;
        Vessel basis = Vessel.SpawnBase(Zone, plan, (at with { Y = at.Y - Deep * cell }).ToNumerics(), 0.4f);
        for (int i = 0; i < 60 * 20 && basis.PendingShapes > 0; i++) yield return 0;
        foreach (int x in Play.Drive.Wait(30)) yield return x;

        Structure Lump()
        {
            var s = new Structure(cat) { Name = "Lump", Mode = CoreMode.Flight };
            s.Set(new Int3(0, 0, 0), Building.Make(s, cat.Type("iron-plated")));
            s.Set(new Int3(1, 0, 0), Building.Make(s, cat.Type("iron-plated")));
            s.DirtyChunks.Clear();
            return s;
        }
        // How far the deepest of its blocks' middles is in the ground itself, m.
        float Under(Vessel v)
        {
            float most = 0f;
            foreach (var (p, _) in v.Structure.Cells())
            {
                Vector3 w = v.ToWorld(StructureBridge.CellCenter(v.Structure, p));
                float up = 0f;
                for (; up < 6f && Zone.Grounds.Solid(w + Vector3.Up * up); up += 0.05f) { }
                most = MathF.Max(most, up);
            }
            return most;
        }
        int back = 0;
        void Put(RescueInfo _) => back++;
        Zone.Physics.Rescued += Put;
        var falls = new List<(string What, bool Over, bool Its, float Deep, int Back, bool Lies)>();
        foreach (var (what, make) in new (string, Func<Structure>)[] { ("two plates", Lump), ("a Skiff's wreck", () => TestRows.Ours(_game.StarterPlan)) })
            for (int k = 0; k < (what == "two plates" ? 6 : 2); k++)
            {
                bool over = k % 2 == 0;
                Vector3 to = at + (over ? new Vector3((k - 2) * 1.2f, 0f, 1f - k * 0.7f) : Vector3.Right.Rotated(Vector3.Up, k * 1.3f) * (Wide + 9f));
                to.Y = Zone.Grounds.Top(to.X, to.Z);
                Structure s = make();
                Vessel v = Vessel.Spawn(Zone, s, (to + Vector3.Up * (0.8f + (0.5f - s.Bounds().min.Y) * s.Grid.CellSize)).ToNumerics(), 0.3f * k, landed: false);
                Zone.Physics.MakeWreck(v.Body);
                int before = back, its = 0, still = 0;
                float deep = 0f;
                for (int i = 0; i < 60 * 12 && still < 60 && Zone.Vessels.Contains(v); i++)
                {
                    yield return 0;
                    deep = MathF.Max(deep, Under(v));
                    if (v.Body.Frame == basis.Body) its++;
                    still = i > 60 && v.Body.WorldVelocity.Length() < 0.05f ? still + 1 : 0;
                }
                falls.Add((what, over, its > 0, deep, back - before, still >= 60));
                if (Zone.Vessels.Contains(v)) Zone.Remove(v);
                foreach (int x in Play.Drive.Wait(10)) yield return x;
            }
        Zone.Physics.Rescued -= Put;
        Zone.Remove(basis);
        if (!falls.Any(f => f.Over && f.Its) || falls.Any(f => !f.Over && f.Its))
        {
            Fail($"set-up: what falls over a buried base is held by it, and what falls beside it is not ({string.Join("; ", falls.Select(f => $"{f.What} {(f.Over ? "over" : "beside")}, held {f.Its}"))})");
            yield break;
        }
        Check(falls.All(f => f.Deep < 0.1f && f.Back == 0 && f.Lies),
            $"what breaks loose over a base's buried roof falls on the ground there and lies on it, as beside the base ({string.Join("; ", falls.Select(f => $"{f.What} {(f.Over ? "over it" : "beside it")}: {f.Deep:F2} m into the ground, put back {f.Back} times, {(f.Lies ? "lies still" : "never still")}"))})");
    }
}
