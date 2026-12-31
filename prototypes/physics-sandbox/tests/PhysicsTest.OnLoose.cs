using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using PhysicsSandbox.World;
using ShipHandling.Handling;
using N = System.Numerics;
using SInt3 = GalHack.Structures.Int3;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace PhysicsSandbox;

/// <summary>
/// A craft let down on something loose that itself lies on the ground, far lighter than it. It lies on that as on the ground, on its hull or its feet: it reads the speed it goes at, is unhurt let down gently,
/// comes to rest without a jump and is landed; and it comes down again, and lands, when that is taken away, shoved out from under it or broken. Dropped on it hard it is hurt as by the ground, once.
/// (-- --loose runs only this.)
/// </summary>
public partial class PhysicsTest
{
    IEnumerable<int> OnLoose()
    {
        var view = new SubViewport { OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, Size = new Vector2I(2, 2) };
        AddChild(view);
        var w = new SandboxWorld { Visuals = false, Populate = false };
        view.AddChild(w);
        w.SpawnPlayer(w.Ground(30f, 30f) + N.Vector3.UnitY * 0.05f);
        w.Weather.Calm = true;
        for (int i = 0; i < 3; i++) yield return 0;

        N.Vector3 spot = w.Ground(-12f, -10f);
        int landed = 0;
        Ship ship = null;
        void Lands(Body b) { if (b == ship?.Body) landed++; }
        w.Physics.Landed += Lands;

        // What it comes down on: as high as its legs reach down past its belly and one over, under its middle; or as broad as all its feet stand.
        Structure plan = w.LoadBlueprint(SandboxWorld.Shuttle);
        var (min, max) = plan.Bounds();
        GearSpec[] gear = new StructureVessel(plan, w.Handling).LandingGear.ToArray();
        float legs = gear.Max(g => g.Length - g.Position.Y), belly = 0.5f - min.Y;
        var middle = new N.Vector3((min.X + max.X) * 0.5f, 0f, (min.Z + max.Z) * 0.5f);
        int tall = (int)MathF.Ceiling(legs - belly) + 1, broad = (int)MathF.Ceiling(gear.Max(g => MathF.Max(MathF.Abs(g.Position.X - middle.X), MathF.Abs(g.Position.Z - middle.Z)))) + 1;
        Ship Block(int high, int wide)
        {
            var s = new Structure(w.Catalogue) { Name = "Loose block" };
            for (int x = -wide; x <= wide; x++)
                for (int y = 0; y < high; y++)
                    for (int z = -wide; z <= wide; z++)
                        s.Set(new SInt3(x, y, z), Building.Make(s, x == 0 && y == 0 && z == 0 ? w.Catalogue.CoreType : w.Catalogue.Type("iron-plated")));
            s.DirtyChunks.Clear();
            Ship block = w.SpawnVessel(s, spot + N.Vector3.UnitY * 0.55f, 0f, landed: false);
            w.Physics.MakeWreck(block.Body);
            return block;
        }
        Ship Over(float bottom, float by, bool powered)
        {
            Ship s = w.SpawnVessel(w.LoadBlueprint(SandboxWorld.Shuttle), new N.Vector3(spot.X, bottom + by, spot.Z) - middle, 0f, landed: false);
            s.Flight.Input = powered ? PilotInput.Hands(new Vector3(0f, -0.2f, 0f)) : PilotInput.Autopilot;
            if (!powered)
                foreach (Ship cut in s.ShootThrough(FlightPower(s)).wrecks) w.Remove(cut);
            return s;
        }

        foreach (var (way, goes) in new[] { ("let fall", "taken away"), ("on its hull", "taken away"), ("let fall", "shoved out from under it"), ("on its hull", "shoved out from under it"), ("let fall", "broken"),
                     ("on its feet", "taken away"), ("on its feet", "shoved out from under it") })
        {
            bool powered = way != "let fall", feet = way == "on its feet";
            Ship block = Block(tall, feet ? broad : 1);
            for (int i = 0; i < 120; i++) yield return 0;
            float top = block.Body.WorldPosition.Y + tall - 0.5f, reach = feet ? legs : belly;
            landed = 0;
            ship = Over(top + reach, 0.6f, powered);

            // Till it is landed, and a second more: how long it lay still, what it read then, and the most it rose in a tick.
            float read = 0f, last = ship.Body.WorldPosition.Y, rose = 0f;
            int still = 0, lay = 0;
            for (int i = 0, after = 0; i < 600 && after < 60; i++)
            {
                yield return 0;
                if (landed > 0) after++;
                float y = ship.Body.WorldPosition.Y;
                still = MathF.Abs(y - last) < 0.001f ? still + 1 : 0;
                rose = MathF.Max(rose, y - last);
                last = y;
                if (still < 10) continue;
                if (landed == 0) lay++;
                read = MathF.Max(read, ship.Body.WorldVelocity.Length());
                if (powered && still > 60) ship.Flight.Input = PilotInput.LetGo; // (held down a second as it lies there, then let go)
            }
            float over = ship.Body.WorldPosition.Y - reach - top, was = ship.Body.WorldPosition.Y;
            string who = powered ? $"a craft its pilot sets down {way}" : "a craft without power, let fall 0.6 m";
            int on = ship.Vessel.Gear.FootBody.Count(b => b == block.Body);
            if (feet ? on == 0 : MathF.Abs(over) > 0.1f || ship.Vessel.Gear.Attached) Fail($"SET-UP MISS: {who} on a loose block doesn't lie on it: {over:F2} m over its top, {on} feet on it, a foot on something {ship.Vessel.Gear.Attached}");
            Check(landed == 1 && ship.Vessel.Frozen && read < 0.3f && rose < 0.05f && ship.Body.Damage == 0f,
                $"{who} on a loose block that lies on the ground comes to rest on it, unhurt and without a jump, and is landed, never reading a speed it doesn't go at ({ship.Body.Mass / 1000f:F0} t on {block.Body.Mass / 1000f:F1} t, {tall} m high; "
                + $"landed {landed} times, {lay} ticks still before that, reading up to {read:F2} m/s; up {rose * 100f:F1} cm in a tick at most, hurt {ship.Body.Damage:F2}; {(feet ? $"{on} feet on it" : $"{over * 100f:F1} cm over the block's top")})");

            landed = 0;
            if (goes == "taken away") w.Remove(block);
            else if (goes == "broken")
                foreach (Ship piece in block.ShootThrough(block.Structure.Blocks().Where(e => e.Item1.Y > 0).Select(e => e.Item1).ToArray()).wrecks) w.Remove(piece);
            N.Vector3 before = block.Body.WorldPosition;
            if (goes == "shoved out from under it") w.Physics.AddImpulse(block.Body, new N.Vector3(block.Body.Mass * (feet ? 25f : 14f), 0f, 0f), ForceKind.Contact);
            for (int i = 0; i < 600 && landed == 0; i++) yield return 0;
            float fell = was - ship.Body.WorldPosition.Y;
            string went = goes == "taken away" ? "" : $"; the block {N.Vector3.Distance(block.Body.WorldPosition, before):F1} m from its place";
            Check(landed == 1 && ship.Vessel.Frozen && fell > 0.5f, $"and when the block is {goes} it comes down, and lands on what is there ({fell:F2} m lower, landed {landed} times, on its feet {ship.Vessel.Gear.Attached}{went})");
            w.Remove(ship);
            if (goes != "taken away") w.Remove(block);
            for (int i = 0; i < 5; i++) yield return 0;
        }

        // Dropped on it from 8 m, and on a fixed one of the same shape.
        var hurts = new List<(float Craft, int Hits, float Block, float Closing, float Rose)>();
        foreach (bool loose in new[] { false, true })
        {
            Ship block = loose ? Block(tall, 1) : null;
            StaticBody3D rock = null;
            if (!loose)
            {
                rock = new StaticBody3D { CollisionLayer = Layers.World, CollisionMask = 0, Position = (spot + N.Vector3.UnitY * (tall * 0.5f)).ToGodot() };
                rock.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(3f, tall, 3f) } });
                w.AddChild(rock);
            }
            for (int i = 0; i < 120; i++) yield return 0;
            landed = 0;
            int hits = 0;
            float hardest = 0f, rose = 0f;
            void Hits(ImpactInfo hit)
            {
                if (hit.Body != ship.Body && hit.Other != ship.Body) return;
                if (hit.Damage > 0f) hits++;
                hardest = MathF.Max(hardest, hit.Speed);
            }
            ship = Over((loose ? block.Body.WorldPosition.Y - 0.5f : spot.Y) + tall + belly, 8f, powered: false);
            w.Physics.Impact += Hits;
            for (int i = 0, after = 0; i < 900 && after < 60; i++)
            {
                float y = ship.Body.WorldPosition.Y;
                yield return 0;
                rose = MathF.Max(rose, ship.Body.WorldPosition.Y - y);
                if (landed > 0) after++;
            }
            w.Physics.Impact -= Hits;
            hurts.Add((ship.Body.Damage, hits, block?.Body.Damage ?? 0f, hardest, rose));
            w.Remove(ship);
            if (loose) w.Remove(block);
            else
            {
                w.RemoveChild(rock);
                rock.QueueFree();
            }
            for (int i = 0; i < 5; i++) yield return 0;
        }
        var (hard, soft) = (hurts[0], hurts[1]);
        if (hard.Craft <= 0f) Fail($"SET-UP MISS: a craft dropped 8 m on a fixed block isn't hurt ({hard.Closing:F1} m/s)");
        Check(MathF.Abs(soft.Craft - hard.Craft) < 0.1f * hard.Craft && soft.Hits == hard.Hits && soft.Block > 0f && soft.Rose < hard.Rose + 0.02f,
            $"a craft dropped 8 m on a loose block that lies on the ground is hurt as by a fixed one, once, and the block takes its share (hurt {soft.Craft:F2} at {soft.Closing:F1} m/s in {soft.Hits} blows, by the fixed one {hard.Craft:F2} at "
            + $"{hard.Closing:F1} m/s in {hard.Hits}; the block {soft.Block:F2}; thrown up {soft.Rose * 100f:F1} cm in a tick at most, by the fixed one {hard.Rose * 100f:F1})");

        w.Physics.Landed -= Lands;
        view.QueueFree();
        for (int i = 0; i < 3; i++) yield return 0;
    }
}
