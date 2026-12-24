using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Vessels;

namespace Slice.Tests;

/// <summary>
/// Four rooms round two lamps, for what a lamp's light goes through: the lit room (z 1 to 5) with a lamp, one past a door from it (z 7 to 11), one past a pane
/// (x 7 to 11), and one over it with a lamp of its own. All sealed: with no lamp each is black, whatever the hour.
/// </summary>
public static class LampRooms
{
    public static readonly Int3 Lit = new(3, 3, 3), Above = new(3, 7, 3), Door = new(2, 1, 6), Floor = new(2, 4, 2);
    /// <summary>The rooms' air, from and to: the lit one, past the door, past the pane, over it.</summary>
    public static readonly (Int3 From, Int3 To)[] Rooms = { (new(1, 1, 1), new(5, 3, 5)), (new(1, 1, 7), new(5, 3, 11)), (new(7, 1, 1), new(11, 3, 5)), (new(1, 5, 1), new(5, 7, 5)) };

    public static bool In(Int3 p, int room) => Within(p, Rooms[room].From, Rooms[room].To, 0);

    static bool Within(Int3 p, Int3 a, Int3 b, int by) => p.X >= a.X - by && p.X <= b.X + by && p.Y >= a.Y - by && p.Y <= b.Y + by && p.Z >= a.Z - by && p.Z <= b.Z + by;

    /// <summary>The rooms' own air, a room at a time.</summary>
    public static IEnumerable<Int3> Air(int room)
    {
        var (a, b) = Rooms[room];
        for (int y = a.Y; y <= b.Y; y++) for (int z = a.Z; z <= b.Z; z++) for (int x = a.X; x <= b.X; x++) yield return new Int3(x, y, z);
    }

    public static Vessel Build(Game.Game game, Vector3 ground, float yaw)
    {
        Catalogue cat = game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Lamp rooms", Mode = CoreMode.Base };
        Block wall = Building.Make(s, cat.Type("hardened-plated")), pane = Building.Make(s, cat.Type("glass-plated"));
        for (int x = 0; x <= 14; x++) for (int z = -5; z <= 12; z++) s.Set(new Int3(x, 0, z), wall);
        s.Set(Door, Building.Make(s, cat.Type("door-plain-2x2x1")));
        for (int y = 1; y <= 8; y++) for (int z = 0; z <= 12; z++) for (int x = 0; x <= 12; x++)
        {
            var p = new Int3(x, y, z);
            if (s.Has(p) || Enumerable.Range(0, 4).Any(r => In(p, r)) || !Rooms.Any(r => Within(p, r.From, r.To, 1))) continue;
            s.Set(p, x == 6 && y is 1 or 2 && x == 6 && z is >= 2 and <= 4 ? pane : wall);
        }
        Orientations.TryParse("+z-y", out int down);
        foreach (Int3 at in new[] { Lit, Above }) s.Set(at, Building.Make(s, cat.Type("light"), null, down));
        s.SetCore(new Int3(2, 1, -4), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.Set(new Int3(5, 1, -4), Building.Make(s, cat.Type("command-chair")));
        s.Set(new Int3(8, 1, -4), Building.Make(s, cat.Type("generator-t1")));
        s.Set(new Int3(11, 1, -4), Building.Make(s, cat.Type("capacitor-t1")));
        s.Set(new Int3(14, 1, -4), Building.Make(s, cat.Type("container-t1")));
        s.DirtyChunks.Clear();
        Vessel v = Vessel.SpawnBase(game.Zone, s, ground.ToNumerics(), yaw);
        foreach (var (p, _) in s.Blocks()) if (p.Y == 0) v.ClearGround(p);
        v.Storage.Add("biofuel", 40);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        return v;
    }

    /// <summary>A lamp switched on or off, as the build tool does it.</summary>
    public static void Switch(Vessel v, Int3 lamp, bool on)
    {
        Block b = v.Structure.Get(lamp);
        b.Flags = on ? b.Flags & ~BlockFlags.Off : b.Flags | BlockFlags.Off;
        v.Structure.Set(lamp, b);
        v.ApplyEdits();
    }
}
