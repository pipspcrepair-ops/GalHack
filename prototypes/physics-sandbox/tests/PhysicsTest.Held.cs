using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.World;
using ShipHandling.Handling;
using N = System.Numerics;
using SInt3 = GalHack.Structures.Int3;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace PhysicsSandbox;

/// <summary>
/// A hull that comes down on the ground at any steady speed is told of it, and lies there: at the margin a tick and a little over (20 to 24 mm), the engine's sweep holds it off and says nothing, and a
/// ship that sank at just that speed lay on the bed for good and read as sinking. So is one that comes down in a cleft, neither side of which is a floor but which hold it up between them. Held off a wall,
/// or one such side, it stands on nothing; and with its sides against both walls of a gap a craft flies on as its pilot asks. When a side of the cleft goes it comes down. (-- --held runs only this.)
/// </summary>
public partial class PhysicsTest
{
    IEnumerable<int> HeldOff()
    {
        Structure Plates(int wide)
        {
            var s = new Structure(_w.Catalogue) { Name = "Plate hull", GravityOn = false };
            for (int x = 0; x < wide; x++)
                for (int y = 0; y < 2; y++)
                    for (int z = 0; z < 3; z++)
                        s.Set(new SInt3(x, y, z), Building.Make(s, x == 0 && y == 0 && z == 0 ? _w.Catalogue.CoreType : _w.Catalogue.Type("iron-plated")));
            s.DirtyChunks.Clear();
            return s;
        }
        N.Vector3 spot = _w.Ground(-12f, -10f), air = spot + new N.Vector3(0f, 30f, 0f);
        Ship ship = _w.SpawnVessel(Plates(3), air, 0f, landed: false);
        var wall = new StaticBody3D { CollisionLayer = Layers.World, CollisionMask = 0, Position = (air + new N.Vector3(4f, 0f, 0f)).ToGodot() };
        wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1f, 8f, 8f) } });
        _w.AddChild(wall);
        yield return 0;

        // Every steady speed from 19 to 24 mm a tick: gravity's part of each tick is taken off, as a pilot or the water holds it.
        var never = new List<float>();
        var stood = new List<float>();
        float read = 0f;
        int tried = 0, still = 0;
        foreach (bool down in new[] { true, false })
            for (float mm = 19f; mm < 24.05f; mm += 0.1f)
            {
                N.Vector3 way = (down ? -N.Vector3.UnitY : N.Vector3.UnitX) * (mm * 0.001f / Dt);
                ship.Vessel.Place(ship.Body, down ? spot + N.Vector3.UnitY * 0.65f : air, 0f);
                ship.Binding.Teleport();
                bool told = false;
                float last = 0f;
                for (int i = 0; i < 70 && !told; i++)
                {
                    ship.Body.InParentVelocity = way - _w.Physics.GravityAt(ship.Body) * Dt;
                    yield return 0;
                    float at = down ? ship.Body.InParentPosition.Y : ship.Body.InParentPosition.X;
                    if (i > 5 && MathF.Abs(at - last) < 1e-4f) still++;
                    last = at;
                    told = ship.Body.OnFloor || ship.Body.Underfoot != null || ship.Vessel.Settling || ship.Vessel.Frozen;
                    if (told && down) read = MathF.Max(read, ship.Body.InParentVelocity.Length());
                }
                tried++;
                if (down && !told) never.Add(mm);
                if (!down && told) stood.Add(mm);
            }
        if (tried < 100 || still < 50) Fail($"SET-UP MISS: a hull driven at the ground and at a wall was never held off either: {still} ticks still in {tried} tries");
        Check(never.Count == 0, $"a hull that comes down on the ground at a steady 19.0 to 24.0 mm a tick is told of it, whatever the speed ({(never.Count == 0 ? "every one of 51" : $"never at {string.Join(", ", never.Select(m => $"{m:F1}"))} mm")}; it reads {read:F2} m/s at most as it is)");
        Check(stood.Count == 0, $"one held off a wall at the same speeds, 30 m up, stands on nothing ({(stood.Count == 0 ? "at none of 51" : $"it does at {string.Join(", ", stood.Select(m => $"{m:F1}"))} mm")})");
        _w.Remove(ship);
        wall.QueueFree();

        // A cleft whose sides are 54 degrees steep, just as wide as the hull half a metre under it; and one side of it alone. (Seven wide: it touches them far from its middle.)
        ship = _w.SpawnVessel(Plates(7), air, 0f, landed: false);
        (StaticBody3D right, StaticBody3D left) = Cleft(air + new N.Vector3(3f, -1f, 1f), 3.5f);
        yield return 0;
        var missed = new List<string>();
        float[] speeds = { 0f, 5f, 10f, 15f, 19f, 20.15f, 22f, 25f, 30f, 40f }; // (mm a tick; 0: it falls)
        float moved = 0f;
        foreach (float mm in speeds)
        {
            ship.Vessel.Place(ship.Body, air, 0f);
            ship.Binding.Teleport();
            int landed = 0;
            float at = 0f;
            for (int i = 0; i < 300 && landed < 60; i++)
            {
                if (mm > 0f && !ship.Vessel.Settling && !ship.Vessel.Frozen) ship.Body.InParentVelocity = -N.Vector3.UnitY * (mm * 0.001f / Dt) - _w.Physics.GravityAt(ship.Body) * Dt;
                yield return 0;
                if (!ship.Vessel.Frozen) continue;
                if (landed++ == 0) at = ship.Body.InParentPosition.Y;
                moved = MathF.Max(moved, MathF.Abs(ship.Body.InParentPosition.Y - at));
            }
            float low = air.Y - 0.5f - ship.Body.InParentPosition.Y;
            if (landed < 60 || MathF.Abs(low) > 0.1f) missed.Add($"{(mm > 0f ? $"{mm} mm a tick" : "falling")}: {(landed > 0 ? "landed" : "never landed")}, {low * 100f:F0} cm under where the sides meet it, reading {ship.Body.InParentVelocity.Length():F2} m/s");
        }
        Check(missed.Count == 0 && moved < 0.001f, $"one that comes down in a cleft whose sides are too steep to stand on lies between them and is landed, falling or at a steady 5 to 40 mm a tick ({speeds.Length - missed.Count} of {speeds.Length}"
            + $"{(missed.Count == 0 ? "" : $"; {string.Join("; ", missed)}")})");

        // One side goes, at the hull's edge, 3.5 m from its middle.
        float lay = ship.Body.InParentPosition.Y, sideways = ship.Body.InParentPosition.X;
        _w.RemoveChild(left);
        left.QueueFree();
        N.Vector3 edge = ship.Body.WorldPoint(new N.Vector3(-0.5f, -0.5f, 1f));
        bool slept = ship.Body.Asleep;
        _w.Physics.NotifyChanged(new Region(edge - new N.Vector3(0.5f, 0.5f, 2f), edge + new N.Vector3(0.5f, 0.5f, 2f)));
        for (int i = 0; i < 120; i++) yield return 0;
        Check(slept && lay - ship.Body.InParentPosition.Y > 1f, $"and when one of the sides is dug away it comes down ({lay - ship.Body.InParentPosition.Y:F1} m in two seconds, {sideways - ship.Body.InParentPosition.X:F1} m to that side; it lay asleep {slept})");

        ship.Vessel.Place(ship.Body, air, 0f);
        ship.Binding.Teleport();
        int stands = 0;
        for (int i = 0; i < 60; i++)
        {
            if (i < 40) ship.Body.InParentVelocity = -N.Vector3.UnitY * (0.02015f / Dt) - _w.Physics.GravityAt(ship.Body) * Dt;
            yield return 0;
            if (ship.Body.OnFloor || ship.Vessel.Settling || ship.Vessel.Frozen) stands++;
        }
        Check(stands == 0, $"and on one of the two sides alone it doesn't stand ({stands} of 60 ticks)");
        _w.Remove(ship);
        _w.RemoveChild(right);
        right.QueueFree();

        // With power. In the cleft its pilot holds it down, then climbs out; and between two upright walls a centimetre off either side, up, against one of them, and up again.
        int landings = 0;
        void Lands(Body b) { if (b == ship.Body) landings++; }
        _w.Physics.Landed += Lands;
        ship = _w.SpawnVessel(SandboxWorld.Shuttle, air, 0f, landed: false);
        var (min, max) = ship.Structure.Bounds();
        float half = (max.X - min.X + 1) * 0.5f, belly = 0.5f - min.Y;
        N.Vector3 under = air + new N.Vector3((min.X + max.X) * 0.5f, -belly - 1f, 0f);
        (right, left) = Cleft(under, half);
        int stays = 0, floors = 0;
        float height = 0f;
        IEnumerable<int> Fly(Vector3 stick, int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                ship.Flight.Input = PilotInput.Hands(stick);
                yield return 0;
                if (ship.Body.OnFloor) floors++;
                if (MathF.Abs(ship.Body.InParentPosition.Y - height) < 0.02f) stays++;
                else (height, stays) = (ship.Body.InParentPosition.Y, 0);
            }
        }
        foreach (int x in Fly(new Vector3(0f, -0.4f, 0f), 240)) yield return x;
        float deep = ship.Body.InParentPosition.Y;
        int held = stays, borne = floors;
        foreach (int x in Fly(Vector3.Up, 180)) yield return x;
        float rose = ship.Body.InParentPosition.Y - deep;
        if (held < 60 || air.Y - deep < 0.5f) Fail($"SET-UP MISS: a craft held down in a cleft by its pilot isn't in it: {held} ticks still there, {air.Y - deep:F1} m down");
        Check(landings == 0 && borne == 0 && rose > 3f, $"a craft its pilot holds down in a cleft isn't landed there, and climbs out when asked ({held} ticks still there, {borne} of them on a floor, landed {landings} times; {rose:F1} m up in three seconds)");
        foreach (StaticBody3D b in new[] { right, left }) { _w.RemoveChild(b); b.QueueFree(); }

        StaticBody3D Upright(float x)
        {
            var b = new StaticBody3D { CollisionLayer = Layers.World, CollisionMask = 0, Position = new Vector3(under.X + x, air.Y + 10f, air.Z) };
            b.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1f, 60f, 40f) } });
            _w.AddChild(b);
            return b;
        }
        (right, left) = (Upright(half + 0.51f), Upright(-half - 0.51f));
        ship.Vessel.Place(ship.Body, air, 0f);
        ship.Binding.Teleport();
        floors = landings = 0;
        foreach (int x in Fly(Vector3.Up, 90)) yield return x;
        foreach (int x in Fly(Vector3.Right, 60)) yield return x;
        foreach (int x in Fly(Vector3.Zero, 60)) yield return x;
        float before = ship.Body.InParentPosition.Y;
        foreach (int x in Fly(Vector3.Up, 90)) yield return x;
        Check(landings == 0 && floors == 0 && ship.Body.InParentPosition.Y - before > 1f, $"nor is one between two walls a centimetre off its sides, climbing, pressed against one of them or hanging there ({floors} of 300 ticks on a floor, landed {landings} times, {ship.Body.InParentPosition.Y - air.Y:F1} m up in all)");
        _w.Remove(ship);
        foreach (StaticBody3D b in new[] { right, left }) { _w.RemoveChild(b); b.QueueFree(); }

        // What isn't landed on its hull: a hover craft, and what is loose.
        foreach (bool loose in new[] { false, true })
        {
            landings = 0;
            ship = loose ? _w.SpawnVessel(Plates(7), air, 0f, landed: false) : _w.SpawnVessel(SandboxWorld.HoverRover, air, 0f, landed: false);
            (min, max) = ship.Structure.Bounds();
            under = air + new N.Vector3((min.X + max.X) * 0.5f, min.Y - 1f, (min.Z + max.Z) * 0.5f);
            (right, left) = Cleft(under, (max.X - min.X + 1) * 0.5f);
            if (loose) _w.Physics.MakeWreck(ship.Body);
            else ship.Flight.Input = PilotInput.Autopilot;
            for (int i = 0; i < 480; i++) yield return 0;
            N.Vector3 then = ship.Body.WorldPosition;
            for (int i = 0; i < 60; i++) yield return 0;
            GD.Print($"  ({(loose ? "a loose hull" : "a hover craft")} in the cleft after eight seconds: {air.Y - ship.Body.WorldPosition.Y:F3} m lower than it was let go, went {N.Vector3.Distance(then, ship.Body.WorldPosition) * 1000f:F1} mm in the last second, "
                + $"reads {ship.Body.WorldVelocity.Length():F3} m/s, landed {landings} times, asleep {ship.Body.Asleep})");
            _w.Remove(ship);
            foreach (StaticBody3D b in new[] { right, left }) { _w.RemoveChild(b); b.QueueFree(); }
        }
        _w.Physics.Landed -= Lands;
        for (int i = 0; i < 3; i++) yield return 0;

        // Two sides 54 degrees steep, this far to either side of a point where a hull so wide meets both.
        (StaticBody3D, StaticBody3D) Cleft(N.Vector3 foot, float half)
        {
            const float Steep = 54f * MathF.PI / 180f;
            StaticBody3D Side(float to)
            {
                var side = new StaticBody3D { CollisionLayer = Layers.World, CollisionMask = 0 };
                var normal = new Vector3(-to * MathF.Sin(Steep), MathF.Cos(Steep), 0f);
                side.Transform = new Transform3D(new Basis(Vector3.Back, to * Steep), foot.ToGodot() + new Vector3(to * half, 0f, 0f) - normal * 0.2f);
                side.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(half * 4f, 0.4f, 24f) } });
                _w.AddChild(side);
                return side;
            }
            return (Side(1f), Side(-1f));
        }
    }
}
