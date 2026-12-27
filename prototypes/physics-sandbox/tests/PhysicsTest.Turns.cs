using System;
using System.Collections.Generic;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using PhysicsSandbox.World;
using N = System.Numerics;
using SInt3 = GalHack.Structures.Int3;
using Structure = GalHack.Structures.Structure;
using static GalHack.Testing.Checks;

namespace PhysicsSandbox;

/// <summary>
/// A hull that is already in something solid, turned a degree a tick where it is held (T4.8): what it is stuck in lets it into nothing
/// else, and it can still turn its way out. The hull is a plain 3 by 1 by 9 m slab turning about its middle, 0.5 m into each thing it is
/// stuck in. (-- --turns runs only this.)
/// </summary>
public partial class PhysicsTest
{
    const float StuckIn = 0.5f;

    IEnumerable<int> TurnsWhenStuck()
    {
        GD.Print("-- a stuck hull, turned --");
        var made = new List<Node>();
        void Solid(N.Vector3 middle, Vector3 size)
        {
            var body = new StaticBody3D { Name = "Solid", CollisionLayer = Layers.World, CollisionMask = 0 };
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
            _w.AddChild(body);
            body.GlobalPosition = middle.ToGodot();
            made.Add(body);
        }
        Ship Slab(N.Vector3 at)
        {
            var s = new Structure(_w.Catalogue) { Name = "Slab", Mode = CoreMode.Base, GravityOn = false };
            for (int x = -1; x <= 1; x++)
                for (int z = -4; z <= 4; z++)
                    s.Set(new SInt3(x, 0, z), Building.Make(s, _w.Catalogue.Type("iron-plated")));
            s.DirtyChunks.Clear();
            Ship ship = Ship.SpawnVessel(_w, s, at, 0f, landed: false);
            ship.Body.Controller = null; // only this turns it
            return ship;
        }
        // Its turn asked for a degree a tick, where it stands: it has what the turn rule gave it of that.
        IEnumerable<int> Turned(Ship ship, N.Vector3 axis, int degrees)
        {
            N.Vector3 at = ship.Body.InParentPosition;
            for (int i = 0; i <= degrees; i++)
            {
                (ship.Body.InParentPosition, ship.Body.InParentVelocity, ship.Body.InParentAngularVelocity) = (at, N.Vector3.Zero, N.Vector3.Zero);
                if (i > 0) // (a tick where it stands first: a turn starts from where its last tick left it)
                    ship.Body.InParentRotation = N.Quaternion.Normalize(N.Quaternion.CreateFromAxisAngle(axis, MathF.PI / 180f) * ship.Body.InParentRotation);
                yield return 0;
            }
            ship.Body.InParentPosition = at;
        }
        // Is the ground under the slab, and a metre round it, level within half a metre and whole? (A cell is solid when its middle is under the surface.)
        bool Level(float x, float z)
        {
            if (MathF.Abs(x) < 40f && MathF.Abs(z) < 40f || MathF.Abs(z - SandboxTerrain.LaneZ) < 20f) return false;
            float middle = _w.Ground(x, z).Y;
            for (int i = -3; i <= 3; i++)
                for (int j = -6; j <= 6; j++)
                {
                    float made = _w.Ground(x + i, z + j).Y;
                    if (MathF.Abs(made - middle) > 0.25f || _w.GroundTop(x + i, z + j) < made - 0.6f) return false;
                }
            return true;
        }
        float Degrees(Ship ship) => 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(ship.Body.InParentRotation.W))) * 180f / MathF.PI;

        // Beside a mast it stands half a metre in, level ground 30 cm under it: its nose turned down. The checks before this one leave the ground
        // round the parked craft full of holes: it stands where the ground is as it was made.
        N.Vector3? level = null;
        for (float x = -100f; x <= 40f && level == null; x += 4f)
            for (float z = -100f; z <= 100f && level == null; z += 4f)
                if (Level(x, z)) level = _w.Ground(x, z);
        if (level is not N.Vector3 field) { Fail("SET-UP MISS: no level ground in the sandbox that nothing has dug"); yield break; }
        GD.Print($"  (set-up: the hull stands over level ground at {field.X:F0}, {field.Z:F0}, not dug)");
        float high = 0f;
        for (int x = -4; x <= 4; x++)
            for (int z = -6; z <= 6; z++) high = MathF.Max(high, _w.Ground(field.X + x, field.Z + z).Y);
        Ship held = Slab(new N.Vector3(field.X, high + 0.8f, field.Z));
        Solid(held.Body.InParentPosition + new N.Vector3(1.5f - StuckIn + 0.6f, 0f, 0f), new Vector3(1.2f, 0.6f, 0.6f));
        foreach (int x in Turned(held, -N.Vector3.UnitX, 25)) yield return x;
        float under = 0f;
        for (int x = -1; x <= 1; x++)
            foreach (float z in new[] { -4.5f, 4.5f })
            {
                N.Vector3 keel = held.Body.InParentPoint(new N.Vector3(x, -0.5f, z));
                under = MathF.Max(under, _w.Ground(keel.X, keel.Z).Y - keel.Y);
            }
        Check(Degrees(held) > 1f && under < 0.05f,
            $"a hull stuck in a mast turns no deeper into the ground beside it than it was: {Degrees(held):F1} of 25 degrees, its end {under * 100f:F0} cm under the ground");
        _w.Remove(held);
        foreach (Node n in made) n.QueueFree();
        made.Clear();
        yield return 0;

        // In the air between two rocks, one at its nose on its right and one at its tail on its left: a turn to its left frees it of both.
        Ship wedged = Slab(new N.Vector3(field.X, high + 12f, field.Z));
        foreach (int side in new[] { -1, 1 })
            Solid(wedged.Body.InParentPosition + new N.Vector3(-side * (1.5f - StuckIn + 1f), 0f, side * 3.5f), new Vector3(2f, 3f, 1f));
        foreach (int x in Turned(wedged, -N.Vector3.UnitY, 10)) yield return x;
        float into = Degrees(wedged);
        foreach (int x in Turned(wedged, N.Vector3.UnitY, 25)) yield return x;
        Check(into < 1f && Degrees(wedged) > 24f,
            $"and one wedged between two rocks can still be turned free, but no further in: {into:F1} of 10 degrees the one way, {Degrees(wedged):F1} of 25 the other");
        _w.Remove(wedged);
        foreach (Node n in made) n.QueueFree();
        yield return 0;
    }
}
