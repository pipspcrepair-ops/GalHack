using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace BlockBuilding;

/// <summary>What is inside a structure (<see cref="InsideSet"/>): its rule on a ship made for it, by hand and by harm, cut in two, and against the rule's own words through rolled edits.</summary>
public partial class BuildTest
{
    void InsideTests()
    {
        Run("Inside", TestInside);
        Run("Inside, by hand and by harm", TestInsideAsBuilt);
        Run("Inside, cut in two", TestInsideCut);
        Run("Inside, edit after edit", TestInsideRolled);
    }

    /// <summary>
    /// A ship 9 wide along Z, its floor at 0: a cabin (z -10 to -4) with a door in its back wall, a bay open on both sides (-3 to 3), an open
    /// deck (4 to 10) with a mast 8 high, and behind it a yard walled 2 high round bare ground (11 to 18). It stands on two legs, 2 high.
    /// </summary>
    Structure Yacht()
    {
        Structure s = NewShip();
        void Fill(int x0, int x1, int y0, int y1, int z0, int z1)
        {
            for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++) if (!s.Has(new Int3(x, y, z))) s.Set(new Int3(x, y, z), Block(s, _steel));
        }
        Fill(-4, 4, 0, 0, -10, 10);
        Fill(-4, 4, 4, 4, -10, 3);
        Fill(-4, 4, 1, 3, -10, -10);
        Fill(-4, 4, 1, 3, -4, -4);
        Fill(-4, -4, 1, 3, -10, -4);
        Fill(4, 4, 1, 3, -10, -4);
        Fill(4, 4, 1, 8, 10, 10);
        Fill(-4, 4, 0, 2, 18, 18);
        Fill(-4, -4, 0, 2, 11, 18);
        Fill(4, 4, 0, 2, 11, 18);
        Fill(-4, 3, 1, 2, 10, 10);
        Fill(-4, -4, -2, -1, -10, -10);
        Fill(4, 4, -2, -1, 18, 18);
        for (int y = 1; y <= 2; y++) s.Clear(new Int3(0, y, -4));
        s.Set(new Int3(0, 1, -4), Block(s, _door));
        return s;
    }

    void TestInside()
    {
        Structure s = Yacht();
        InsideSet set = s.Inside;
        _ = set.Box;
        // The first yard looked for in this run: what finds it was compiled with the first set (left to this moment, it holds up a tick of the game's).
        long compiled = System.Runtime.JitInfo.GetCompiledILBytes(true);
        double took = System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds;
        bool yard = set.Has(new Int3(0, 1, 14));
        compiled = System.Runtime.JitInfo.GetCompiledILBytes(true) - compiled;
        took = System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds - took;
        Check(yard && compiled < 3000, $"the first yard ever looked for waits for no long code to be compiled ({compiled} bytes of it, {took:F1} ms)");

        bool All(bool inside, params (int X, int Y, int Z)[] cells) => cells.All(c => set.Has(new Int3(c.X, c.Y, c.Z)) == inside);
        Check(All(true, (0, 1, -7), (3, 3, -5), (0, 1, -4)) && set.Roofed(new Int3(0, 2, -7)), "a cabin is inside its ship to its walls and doorway, under a roof");
        Check(All(true, (-4, 1, 0), (4, 3, 3), (0, 2, 0)) && All(false, (-5, 1, 0), (5, 2, 0)) && set.Roofed(new Int3(4, 1, 0)),
            "a bay open on both sides is inside to the end of its floor and no further");
        Check(All(true, (0, 1, 7), (-4, 8, 5), (0, 5, 0)) && All(false, (0, 9, 7), (0, 9, 0)) && !set.Roofed(new Int3(0, 1, 7)),
            "an open deck and the roof's top are inside up to the ship's highest block, with no roof over them");
        Check(All(true, (0, 0, 14), (3, 2, 17), (0, 1, 11)) && All(false, (0, 3, 14), (0, -1, 14)) && !set.Roofed(new Int3(0, 1, 14)),
            "a yard walled round bare ground is inside as high as its walls stand");
        Check(All(false, (0, -1, 0), (-3, -2, -9), (0, 0, 20), (5, 0, 14), (0, 1, -11)), "under the hull between its legs, past its ends and beside its walls is not inside");

        Orientations.TryParse("-y+z", out int down);
        s.Set(new Int3(0, -1, 0), Block(s, _steel, "half", down));
        float over = 0.5f - 0.05f;
        bool under = set.Has(new System.Numerics.Vector3(0f, -1f - over, 0f)), step = false;
        s.Clear(new Int3(0, -1, 0));
        s.Set(new Int3(5, 0, 7), Block(s, _steel, "half"));
        step = set.Has(new System.Numerics.Vector3(5f, over, 7f));
        Check(step && !under, $"a point over a half block at a deck's edge is inside, one under a half block of its belly is not ({step}, {under})");
        s.Clear(new Int3(5, 0, 7));

        var by = new System.Numerics.Vector3(-4.5f, 1f, 0f);
        bool At(float off, float margin) => set.Near(by - new System.Numerics.Vector3(off, 0f, 0f), margin);
        Check(!At(0.2f, 0f) && At(0.9f, 1f) && !At(1.1f, 1f) && set.Near(new System.Numerics.Vector3(0f, 9.4f, 7f), 1f), "a metre past its edge, sideways or up, is near it, and no further is");

        for (int x = -1; x <= 1; x++) s.Clear(new Int3(x, 1, 18));
        Check(All(false, (0, 1, 14)) && All(true, (0, 0, 14), (0, 2, 14)), "a gap in a yard's wall opens the level it is on, and no other");
        var field = new ForceField(new Int3(-1, 1, 18), new Int3(1, 1, 18), 2, "force-field-t1") { Holding = false };
        s.Fields.Add(field);
        s.AirChanged();
        bool shut = All(true, (0, 1, 14));
        s.Fields.Remove(field);
        s.AirChanged();
        Check(shut && All(false, (0, 1, 14)), $"a force field placed in the gap shuts it, though it is down ({shut}), and taken away opens it again");
    }

    void TestInsideAsBuilt()
    {
        Structure s = Yacht();
        InsideSet set = s.Inside;
        List<Int3> cells = Box(s, 2);
        HashSet<Int3> Now() => cells.Where(set.Has).ToHashSet();
        HashSet<Int3> built = Now();
        bool roofed = set.Roofed(new Int3(0, 1, -7));

        // The roof, the mast, a hole through the deck and one through the yard's wall.
        var gone = cells.Where(c => s.Has(c) && (c.Y == 4 && c.Z < -5 || c.X == 4 && c.Z == 10 && c.Y > 1 || c.Y == 0 && c.Z is > 5 and < 8 && c.X is > 0 and < 4 || c.X == 0 && c.Z == 18)).ToList();
        foreach (Int3 c in gone) s.Destroy(c);
        HashSet<Int3> harmed = Now();
        Check(gone.Count > 60 && harmed.SetEquals(built) && set.Lost == gone.Count, $"{gone.Count} blocks of its roof, mast, deck and yard wall shot away, what is inside is as it was built ({harmed.Count} cells, {built.Count} before)");
        Check(roofed && !set.Roofed(new Int3(0, 1, -7)) && set.Roofed(new Int3(0, 1, 0)), "and only what still has a roof over it is under one");

        // The hole in the deck filled again, then taken apart by hand: that changes it.
        var hole = gone.Where(c => c.Y == 0 && c.Z < 10).ToList();
        foreach (Int3 c in hole) s.Set(c, Block(s, _steel));
        bool same = Now().SetEquals(built);
        foreach (Int3 c in hole) s.Clear(c);
        HashSet<Int3> taken = Now();
        Check(same && hole.All(c => !taken.Contains(c + Int3.UnitY)) && built.Except(taken).All(c => hole.Any(h => (h.X, h.Z) == (c.X, c.Z))),
            $"a floor taken apart by hand goes from it with the cells over it, and nothing else does ({built.Count - taken.Count} cells over {hole.Count})");
    }

    void TestInsideCut()
    {
        Structure s = NewShip();
        for (int z = -3; z <= 70; z++)
            for (int x = -4; x <= 4; x++)
                foreach (int y in new[] { 0, 5 }) if (!s.Has(new Int3(x, y, z))) s.Set(new Int3(x, y, z), Block(s, _steel));
        for (int z = -3; z <= 70; z++) for (int y = 1; y < 5; y++) foreach (int x in new[] { -4, 4 }) s.Set(new Int3(x, y, z), Block(s, _steel));
        // A hole through both decks in the bow, far from the cut, and one in the stern; then the hull shot through at 40.
        foreach (Int3 c in Box(s, 0).Where(c => s.Has(c) && Math.Abs(c.X) < 2 && c.Z is 2 or 3 or 66 or 67).ToList()) s.Destroy(c);
        Box(s, 0).ForEach(c => _ = s.Inside.Has(c)); // (every level known before)
        foreach (Int3 c in Box(s, 0).Where(c => c.Z == 40 && s.Has(c)).ToList()) s.Destroy(c);
        List<Structure> off = Connectivity.SplitOff(s);
        Structure bow = off.SingleOrDefault();
        if (bow == null) { Fail($"set-up: its hull shot through, it is in {off.Count + 1}, not in two"); return; }
        var wide = Enumerable.Range(1, 4).SelectMany(y => Enumerable.Range(-3, 7).SelectMany(x => Enumerable.Range(-3, 74).Select(z => new Int3(x, y, z)))).ToList();
        int stern = wide.Count(c => c.Z < 40 && !s.Inside.Has(c)), other = wide.Count(c => c.Z > 40 && !bow.Inside.Has(c)),
            ghost = wide.Count(c => c.Z >= 64 && s.Inside.Has(c)) + wide.Count(c => c.Z < 16 && bow.Inside.Has(c));
        Check(stern + other + ghost == 0, $"each half keeps its own inside, its holes as they were built, and nothing of the other's ({stern} and {other} cells short, {ghost} of the other's)");
    }

    void TestInsideRolled()
    {
        int wrong = 0, compared = 0, edits = 0, sealedOut = 0, rooms = 0;
        string first = "";
        for (int n = 0; n < 6; n++)
        {
            Random rng = Rolls.Of($"inside {n}");
            Structure s = NewShip();
            var harmed = new HashSet<Int3>();
            Int3 Cell() => new(rng.Next(-20, 21), rng.Next(-6, 13), rng.Next(-20, 21));
            void Put(Int3 c, Block b)
            {
                if (s.Has(c)) return;
                s.Set(c, b);
                harmed.ExceptWith(s.CellsOf(c, b));
            }
            for (int i = 0; i < 14; i++)
            {
                (Int3 a, Int3 b) = (Cell(), Cell());
                (a, b) = (Int3.Min(a, b), Int3.Max(a, b));
                int open = rng.Next(8);
                foreach (Int3 c in Cells(a, b))
                    if ((c.X == a.X || c.X == b.X || c.Y == a.Y || c.Y == b.Y || c.Z == a.Z || c.Z == b.Z) && !(open == 0 && c.Y == b.Y || open == 1 && c.Y is var y && (y == b.Y || y == a.Y) || open == 2 && c.X == a.X))
                        Put(c, Block(s, _steel));
            }
            for (int edit = 0; edit <= 40; edit++, edits++)
            {
                if (edit > 0)
                    switch (rng.Next(4))
                    {
                        case 0:
                            for (int i = 0; i < 12; i++) Put(harmed.Count > 0 && rng.Next(2) == 0 ? harmed.ElementAt(rng.Next(harmed.Count)) : Cell(), Block(s, rng.Next(3) == 0 ? _door : _steel));
                            break;
                        case 1:
                            foreach (Int3 c in Near(s, Cell(), rng, 12)) s.Clear(c);
                            break;
                        default:
                            foreach (Int3 c in Near(s, Cell(), rng, 40))
                                if (s.TryGetBlock(c, out Int3 at, out Block b)) { harmed.UnionWith(s.CellsOf(at, b)); s.Destroy(at); }
                            break;
                    }
                var built = s.Cells().Select(x => x.pos).Concat(harmed).ToHashSet();
                HashSet<Int3> says = InsideOf(built);
                (Int3 lo, Int3 hi) = (built.Aggregate(Int3.Min) - new Int3(2, 2, 2), built.Aggregate(Int3.Max) + new Int3(2, 2, 2));
                // (Some of it each time, so that what is kept from one edit to the next is asked again and not only made.)
                foreach (Int3 c in Cells(lo, hi))
                {
                    if (rng.Next(4) != 0) continue;
                    compared++;
                    if (s.Inside.Has(c) == says.Contains(c)) continue;
                    if (wrong++ == 0) first = $"; first {c} of structure {n} after edit {edit}: {s.Inside.Has(c)}";
                }
            }
            foreach (Room room in Rooms.Detect(s).Sealed) foreach (Int3 c in room.Cells) { rooms++; if (!s.Inside.Has(c)) sealedOut++; }
        }
        Check(wrong == 0 && compared > 1_000_000, $"rolled structures' cells are inside or not as the rule says of them as built, through {edits} edits by hand and by harm ({wrong} of {compared} wrong{first})");
        Check(sealedOut == 0 && rooms > 0, $"and no cell of a sealed room is outside ({sealedOut} of {rooms})");
    }

    static IEnumerable<Int3> Cells(Int3 lo, Int3 hi)
    {
        for (int y = lo.Y; y <= hi.Y; y++)
            for (int z = lo.Z; z <= hi.Z; z++)
                for (int x = lo.X; x <= hi.X; x++) yield return new Int3(x, y, z);
    }

    static List<Int3> Box(Structure s, int round) => Cells(s.Bounds().min - new Int3(round, round, round), s.Bounds().max + new Int3(round, round, round)).ToList();

    /// <summary>Up to so many cells of a structure's blocks, the nearest to a place.</summary>
    static List<Int3> Near(Structure s, Int3 at, Random rng, int most) =>
        s.Cells().Select(x => x.pos).Where(c => c != Int3.Zero).OrderBy(c => (c - at).ToVector3().LengthSquared()).Take(rng.Next(1, most)).ToList();

    /// <summary>The rule in its own words, cell by cell: over a block and no higher than the top, or not reached along its level from the edge.</summary>
    static HashSet<Int3> InsideOf(HashSet<Int3> built)
    {
        var inside = new HashSet<Int3>();
        (Int3 lo, Int3 hi) = (built.Aggregate(Int3.Min) - new Int3(1, 1, 1), built.Aggregate(Int3.Max) + new Int3(1, 1, 1));
        for (int z = lo.Z; z <= hi.Z; z++)
            for (int x = lo.X; x <= hi.X; x++)
            {
                bool over = false;
                for (int y = lo.Y; y < hi.Y; y++)
                {
                    if (over) inside.Add(new Int3(x, y, z));
                    over |= built.Contains(new Int3(x, y, z));
                }
            }
        for (int y = lo.Y + 1; y < hi.Y; y++)
        {
            var reached = new HashSet<Int3> { new(lo.X, y, lo.Z) };
            var next = new Queue<Int3>(reached);
            while (next.TryDequeue(out Int3 p))
                foreach (Dir d in new[] { Dir.PosX, Dir.NegX, Dir.PosZ, Dir.NegZ })
                {
                    Int3 q = p + d.Vec();
                    if (q.X >= lo.X && q.X <= hi.X && q.Z >= lo.Z && q.Z <= hi.Z && !built.Contains(q) && reached.Add(q)) next.Enqueue(q);
                }
            foreach (Int3 p in Cells(lo.With(1, y), hi.With(1, y))) if (!built.Contains(p) && !reached.Contains(p)) inside.Add(p);
        }
        return inside;
    }
}
