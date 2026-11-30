using System;
using System.Collections.Generic;
using GalHack.Physics;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.World;
using N = System.Numerics;
using SInt3 = GalHack.Structures.Int3;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace PhysicsSandbox;

/// <summary>
/// Stepping down (T1.9, the bunker's stairs): down a flight of stairs at a walk, as the bunker's way in is walked (a stairs block a
/// metre up each metre, two half-metre treads each), on a base turned to three headings, the feet keep to the treads, never
/// dropping further than a step at once. (-- --steps runs only this.)
/// </summary>
public partial class PhysicsTest
{
    IEnumerable<int> StepsDown()
    {
        Catalogue cat = _w.Catalogue;
        Player p = _w.Player;
        float step = _w.Rules.Walking.StepHeight;
        const int Flight = 6;
        Orientations.TryParse("+y+z", out int rising); // as the bunker's: rising toward -z
        var drops = new List<string>();
        float worstDrop = 0f;
        foreach (float heading in new[] { 0f, 0.6f, 1.1f })
        {
            N.Vector3 at = _w.Ground(-110f, -110f) + N.Vector3.UnitY * 40f; // where the stand-on yard stands, clear of everything

            // Down the flight: from the deck at its head, W toward its foot, looking the way it goes.
            var s = new Structure(cat) { Name = "Flight", Mode = CoreMode.Base, Owner = Building.DefaultOwner, GravityOn = true };
            BlockType steel = cat.Type("iron-plated"), stairs = cat.Type("stairs");
            s.Set(new SInt3(-3, 0, 0), Building.Make(s, cat.CoreType));
            for (int x = -1; x <= 1; x++)
            {
                for (int z = 0; z <= 4; z++) s.Set(new SInt3(x, 0, z), Building.Make(s, steel));
                for (int k = 1; k <= Flight; k++)
                {
                    for (int y = 0; y < k; y++) s.Set(new SInt3(x, y, -k), Building.Make(s, steel));
                    s.Set(new SInt3(x, k, -k), Building.Make(s, stairs, null, rising));
                }
                for (int z = Flight + 1; z <= Flight + 4; z++)
                    for (int y = 0; y <= Flight; y++) s.Set(new SInt3(x, y, -z), Building.Make(s, steel));
            }
            s.DirtyChunks.Clear();
            Ship flight = Ship.SpawnBase(_w, s, at, heading);
            for (int i = 0; i < 5; i++) yield return 0;
            p.PlaceOutside(flight.Body.ToParent(new N.Vector3(0f, Flight + 0.55f, -(Flight + 3))));
            p.Yaw = heading + MathF.PI;
            p.Pitch = 0f;
            for (int i = 0; i < 30; i++) yield return 0;
            N.Vector3 start = flight.Body.ToLocal(p.Body.Position);
            bool onHead = p.Body.OnFloor && MathF.Abs(start.Y - (Flight + 0.5f)) < 0.1f;
            float left = start.Y, drop = 0f;
            int ticks = 0, aloft = 0;
            for (; ticks < 300 && flight.Body.ToLocal(p.Body.Position).Z < 2f; ticks++)
            {
                p.Legs.Move = new N.Vector2(0f, -1f);
                yield return 0;
                float y = flight.Body.ToLocal(p.Body.Position).Y;
                if (!p.Body.OnFloor) { aloft++; continue; }
                drop = MathF.Max(drop, left - y);
                left = y;
            }
            p.Legs.Move = N.Vector2.Zero;
            N.Vector3 end = flight.Body.ToLocal(p.Body.Position);
            bool atFoot = end.Z >= 2f && MathF.Abs(end.Y - 0.5f) < 0.1f;
            worstDrop = MathF.Max(worstDrop, drop);
            GD.Print($"    (heading {heading:F1}: down the flight from z {start.Z:F1} y {start.Y:F2} to z {end.Z:F1} y {end.Y:F2} in {ticks} ticks, {aloft} off its feet, the most dropped at once {drop:F2} m)");
            if (!onHead || !atFoot || drop > step) drops.Add($"heading {heading:F1}: {(onHead ? "" : "not stood on the head first; ")}{(atFoot ? "" : "never down on the foot's deck; ")}dropped {drop:F2} m at once");
            _w.Remove(flight);
        }
        foreach (string d in drops) GD.Print($"    {d}");
        Check(drops.Count == 0, $"down a flight of {Flight} stairs at a walk, at three headings: the feet keep to the treads, never dropping more than a step at once (worst {worstDrop:F2} m)");
        p.PlaceOutside(_w.Ground(1.5f, 8.5f) + N.Vector3.UnitY * 0.05f);
        for (int i = 0; i < 10; i++) yield return 0;
    }
}
