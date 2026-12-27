using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Structures;
using Godot;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The big ship's lights, for LampsTest, the pictures (--view=hall) and the timing (DeviceRoomPerf --hall=1): a sealed hall 40 m by 18 m
/// under a 10 m ceiling with 12 lamps at the brightest step (the wide frigate's bay), 101 more lamps on the deck over it, and 20
/// spotlights outside, more by asking.
/// </summary>
static class LampCraft
{
    /// <summary>The hall inside, in cells: x -20 to 19, y 1 to 10, z -9 to 8. The bow is -z.</summary>
    public const int X0 = -20, X1 = 19, Z0 = -9, Z1 = 8, Top = 10;
    public const int Over = 101;

    public static int Rot(Dir up, Dir back) => Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == back && Orientations.ToWorld(o, Dir.PosY) == up);

    /// <summary>The hall's 12 lamps, 7 m apart along it in two rows 9 m apart.</summary>
    public static readonly Int3[] Hall = Enumerable.Range(0, 12).Select(i => new Int3(-18 + i % 6 * 7, Top, i < 6 ? -5 : 4)).ToArray();

    /// <summary>The pilot's eye: a chair on the deck over the hall, at the bow.</summary>
    public static readonly Vector3 Chair = new(0f, 13.2f, -7.5f);

    /// <param name="over">Lamps on the deck over the hall, anywhere on its ceiling.</param>
    /// <param name="ahead">Spotlights that light the ground ahead: on the bow, and back along the roof and both sides.</param>
    /// <param name="others">Spotlights that light behind and to the sides.</param>
    public static (Structure S, List<Int3> Ahead, List<Int3> Others) Make(Catalogue cat, Random rng, int over = Over, int ahead = 10, int others = 10, int step = 3)
    {
        var s = new Structure(cat) { Name = "Lit hull", Mode = CoreMode.Base };
        Block wall = Building.Make(s, cat.Type("iron-plated"));
        const int High = Top + 6; // the roof, over a deck four metres high
        for (int x = X0 - 1; x <= X1 + 1; x++) for (int y = 0; y <= High; y++) for (int z = Z0 - 1; z <= Z1 + 1; z++)
            if (x == X0 - 1 || x == X1 + 1 || y is 0 or Top + 1 or High || z == Z0 - 1 || z == Z1 + 1) s.Set(new Int3(x, y, z), wall);
        BlockType lamp = cat.Type("light"), spot = cat.Type("spotlight");
        int hung = Rot(Dir.PosZ, Dir.PosY);
        foreach (Int3 c in Hall)
        {
            s.Set(c, Building.Make(s, lamp, rot: hung));
            s.SetLight(c, s.LightAt(c).WithStep(step));
        }
        var ceiling = (from x in Enumerable.Range(X0, X1 - X0 + 1) from z in Enumerable.Range(Z0, Z1 - Z0 + 1) select new Int3(x, High - 1, z)).OrderBy(_ => rng.Next()).Take(over);
        foreach (Int3 c in ceiling) s.Set(c, Building.Make(s, lamp, rot: hung));

        // Each stands on the face its rot's back is to, and shines straight out from it or along the hull (styles 0 and 2).
        int along = Enumerable.Range(0, spot.StyleCount).First(k => spot.Styles[k].Beam.Aim is var a && MathF.Abs(a.Y) > 0.9f);
        // The style that shines along the hull aims down its block: its rot's up is then the way back.
        var bow = from x in Enumerable.Range(X0, X1 - X0 + 1) from y in Enumerable.Range(1, 14) select (At: new Int3(x, y, Z0 - 2), Rot: Rot(Dir.PosY, Dir.PosZ), Style: 0);
        var roof = from x in Enumerable.Range(X0, X1 - X0 + 1) from z in Enumerable.Range(Z0, 10) select (At: new Int3(x, High + 1, z), Rot: Rot(Dir.PosZ, Dir.NegY), Style: along);
        var stern = from x in Enumerable.Range(X0, X1 - X0 + 1) from y in Enumerable.Range(1, 14) select (At: new Int3(x, y, Z1 + 2), Rot: Rot(Dir.PosY, Dir.NegZ), Style: 0);
        var sides = from right in new[] { false, true } from y in Enumerable.Range(1, 14) from z in Enumerable.Range(2, 6) select (At: new Int3(right ? X1 + 2 : X0 - 2, y, z), Rot: Rot(Dir.PosY, right ? Dir.NegX : Dir.PosX), Style: 0);
        List<Int3> Put(IEnumerable<(Int3 At, int Rot, int Style)> where, int n)
        {
            var at = new List<Int3>();
            foreach (var q in where.OrderBy(_ => rng.Next()).Take(n)) { s.Set(q.At, Building.Make(s, spot, rot: q.Rot, style: q.Style)); at.Add(q.At); }
            return at;
        }
        var fore = Put(bow, ahead - ahead / 3).Concat(Put(roof, ahead / 3)).ToList();
        var rest = Put(stern, others - others / 2).Concat(Put(sides, others / 2)).ToList();
        s.SetCore(new Int3(X0, 1, Z0), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        return (s, fore, rest);
    }

    /// <summary>The corridor's length inside and the rooms along each side of it; its air is x -1 to 1, y 1 to 3, z 0 to <see cref="Long"/> - 1.</summary>
    public const int Long = 96, RoomsASide = Long / 6;
    public static int DoorAt(int room) => room * 6 + 2;
    /// <summary>The corridor's own lamps, down the middle of its ceiling.</summary>
    public static IEnumerable<Int3> Down => Enumerable.Range(0, Long / 3).Select(i => new Int3(0, 3, i * 3 + 1));

    /// <summary>A long corridor, a door in each wall every six metres to a room with nine lamps and a window, and panes over it between its lamps.</summary>
    public static Structure Corridor(Catalogue cat)
    {
        var s = new Structure(cat) { Name = "Long corridor", Mode = CoreMode.Base };
        Block wall = Building.Make(s, cat.Type("iron-plated")), pane = Building.Make(s, cat.Type("glass-plated"));
        BlockType lamp = cat.Type("light"), door = cat.Type("door-plain-1x2x1");
        int hung = Rot(Dir.PosZ, Dir.PosY), across = Rot(Dir.PosY, Dir.PosX);
        Int3 foot = Footprint.Box(door, across).min;
        foreach (int side in new[] { -1, 1 })
            for (int r = 0; r < RoomsASide; r++) s.Set(new Int3(side * 2, 1, DoorAt(r)) - foot, Building.Make(s, door, rot: across));
        for (int x = -9; x <= 9; x++) for (int y = 0; y <= 4; y++) for (int z = -1; z <= Long; z++)
        {
            int out_ = Math.Abs(x), along = z % 6;
            var p = new Int3(x, y, z);
            bool shell = y is 0 or 4 || z is -1 or Long || out_ is 2 or 9 || out_ > 2 && along == 5;
            if (!shell || s.Has(p)) continue;
            bool glass = y == 4 && x == 0 && z % 3 == 2 && z < Long || out_ == 9 && y == 2 && along is 1 or 2 or 3 && z is >= 0 and < Long;
            s.Set(p, glass ? pane : wall);
        }
        foreach (Int3 at in Down) s.Set(at, Building.Make(s, lamp, rot: hung));
        foreach (int side in new[] { -1, 1 }) for (int r = 0; r < RoomsASide; r++) for (int i = 0; i < 9; i++)
            s.Set(new Int3(side * (4 + i % 3 * 2), 3, r * 6 + i / 3 * 2), Building.Make(s, lamp, rot: hung));
        s.SetCore(new Int3(3, 1, 0), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        return s;
    }
}
