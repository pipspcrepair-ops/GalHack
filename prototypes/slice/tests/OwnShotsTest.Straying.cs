using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using Godot;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The quick answer to "would a straying shot meet its own ship" (<see cref="Straying"/>) is the slow one's: held against lines looked along
/// one by one, ring by ring, and, kept while the aim, the straying and the build all change, against one worked out afresh each time.
/// </summary>
public partial class OwnShotsTest
{
    void SameAnswers()
    {
        int asked = 0, both = 0, more = 0, far = 0, less = 0, steps = 0, stale = 0, shut = 0, looks = 0;
        string first = "";
        var plans = new List<Structure> { Deck(Rolled.Next(2) == 0 ? "turret-minigun" : "turret-flak") };
        foreach (string f in System.IO.Directory.GetFiles(System.IO.Path.GetDirectoryName(Game.GameData.Own("data/blueprints/shuttle.gbp")), "*.gbp").Order().Concat(Arg("plan") is { } more_ ? new[] { more_ } : Array.Empty<string>()))
            if (Blueprint.Load(System.IO.File.ReadAllText(f), _game.Zone.Data.Catalogue, out _) is { } s) plans.Add(s);
        foreach (Structure s in plans)
        {
            var guns = s.Devices().Where(d => _game.Zone.Data.Mounts.OfItem(s.TypeOf(d.Item2).Id) != null).Select(d => d.Item1).ToList();
            var turrets = guns.Where(g => s.TypeOf(s.Get(g)).Function == "turret" && Aiming.Of(s.LookOf(s.Get(g))) != null).ToList();
            if (turrets.Count == 0) continue;
            float apart = 1f / s.Grid.CellSize;
            Aiming aim = default;
            (float Yaw, float Pitch) Any(Int3 at)
            {
                aim = Aiming.Of(s.LookOf(s.Get(at))).Value;
                return ((float)(Rolled.NextDouble() * Math.Tau - Math.PI), Mathf.Lerp(aim.Least, aim.Most, (float)Rolled.NextDouble()));
            }

            // Against the rings: nothing they find is let through, and nothing is held for that they don't find a hair further out.
            const float hair = 0.02f;
            for (int i = 0; i < 160; i++)
            {
                Int3 at = turrets[Rolled.Next(turrets.Count)];
                var (yaw, pitch) = Any(at);
                float most = Mathf.DegToRad(0.3f + 24f * (float)(Rolled.NextDouble() * Rolled.NextDouble()));
                bool quick = new Straying(s, guns, apart).Strays(at, yaw, pitch, most) == true, slow = Rings(s, at, yaw, pitch, most, guns, apart);
                asked++;
                if (quick && slow) both++;
                if (quick && !slow) { more++; if (!Rings(s, at, yaw, pitch, most + hair, guns, apart)) { far++; if (first == "") first = $"{s.Name}, {at} aimed {yaw:F3}, {pitch:F3} within {most:F3}: held, and no line within {most + hair:F3} meets a thing"; } }
                if (!quick && slow) { less++; if (first == "") first = $"{s.Name}, {at} aimed {yaw:F3}, {pitch:F3} within {most:F3}: let through, and a line meets something"; }
            }

            // Kept: each turret's aim drifting now this way, now that, as it follows a mark; blocks shot away and set back.
            var kept = new Straying(s, guns, apart);
            var plain = s.Blocks().Where(b => s.TypeOf(b.block).Function == "" && !s.TypeOf(b.block).Multi).Select(b => (b.pos, b.block)).ToList();
            var gone = new List<(Int3 At, Block Was)>();
            var on = turrets.Take(4).ToDictionary(t => t, t => (Aim: Any(t), By: (Yaw: 0f, Pitch: 0f)));
            for (int i = 0; i < 400; i++)
            {
                if (i % 7 == 0 && plain.Count > 0)
                {
                    if (gone.Count > 6 || gone.Count > 0 && Rolled.Next(3) == 0) { var (p, was) = gone[0]; gone.RemoveAt(0); s.Set(p, was); }
                    else
                    {
                        // Near a turret as often as not, where one block is a wide angle of its sky.
                        Int3 by = turrets[Rolled.Next(turrets.Count)];
                        var (p, was) = Rolled.Next(2) == 0 ? plain[Rolled.Next(plain.Count)] : plain.OrderBy(b => (b.pos - by).ToVector3().LengthSquared()).ElementAt(Rolled.Next(Math.Min(40, plain.Count)));
                        if (s.Has(p)) { gone.Add((p, was)); s.Clear(p); }
                    }
                }
                foreach (Int3 at in on.Keys.ToList())
                {
                    if (!s.Has(at)) continue;
                    var (now, by) = on[at];
                    if (Rolled.Next(40) == 0) now = Any(at);
                    if (Rolled.Next(20) == 0) by = ((float)(Rolled.NextDouble() - 0.5) * 0.03f, (float)(Rolled.NextDouble() - 0.5) * 0.02f);
                    aim = Aiming.Of(s.LookOf(s.Get(at))).Value;
                    now = (MathF.IEEERemainder(now.Yaw + by.Yaw, MathF.Tau), Math.Clamp(now.Pitch + by.Pitch, aim.Least, aim.Most));
                    on[at] = (now, by);
                    float most = Mathf.DegToRad(0.5f + 12f * (0.5f + 0.5f * MathF.Sin(i * 0.05f)));
                    bool a = kept.Strays(at, now.Yaw, now.Pitch, most) == true, b = new Straying(s, guns, apart).Strays(at, now.Yaw, now.Pitch, most) == true;
                    steps++;
                    if (b) shut++;
                    if (a != b) { stale++; if (first == "") first = $"{s.Name}, {at} aimed {now.Yaw:F3}, {now.Pitch:F3} within {most:F3}: kept {a}, afresh {b}"; }
                }
            }
            looks += kept.Looked;
            foreach (var (p, was) in gone) s.Set(p, was);
        }
        Check(asked > 0 && both > 0 && less == 0 && far == 0, $"a turret holds its fire for every aim a straying shot could meet its own ship from, and for no other ({asked} aims on {plans.Count} craft held against lines looked along one by one: {both} shut by both, {more} by the quick look alone, {far} of them by more than a hair, {less} let through; {first})");
        Check(steps > 0 && shut > 0 && shut < steps && stale == 0, $"what it keeps from tick to tick stays true while it turns, its straying changes and its ship loses blocks and has them set back ({steps} answers, {shut} shut, {stale} not the ones worked out afresh; {looks} looks for them; {first})");
    }

    /// <summary>The slow way: the line itself, and rings of lines round it out to the most, no two half a cell apart at the structure's far end, each followed cell by cell.</summary>
    static bool Rings(Structure s, Int3 anchor, float yaw, float pitch, float most, IReadOnlyList<Int3> guns, float apart)
    {
        if (!s.TryGet(anchor, out Block b)) return false;
        var (low, high) = s.Bounds();
        N.Vector3 lo = low.ToVector3() - new N.Vector3(0.5f), hi = high.ToVector3() + new N.Vector3(0.5f);
        BlockType look = s.LookOf(b);
        var others = new List<(N.Vector3 Min, N.Vector3 Max)>();
        foreach (Int3 gun in guns)
        {
            if (gun == anchor || !s.TryGet(gun, out Block other)) continue;
            N.Vector3 min = new(float.MaxValue), max = new(float.MinValue);
            foreach (Int3 cell in s.CellsOf(gun, other)) (min, max) = (N.Vector3.Min(min, cell.ToVector3() - new N.Vector3(0.5f)), N.Vector3.Max(max, cell.ToVector3() + new N.Vector3(0.5f)));
            others.Add((min, max));
        }
        for (int k = 0, bores = Math.Max(1, Bores.Of(look).Count); k < bores; k++)
        {
            var (mouth, behind) = Bores.Muzzle(look, k, yaw, pitch);
            N.Vector3 from = s.PointOf(anchor, b, mouth), dir = N.Vector3.Normalize(from - s.PointOf(anchor, b, behind));
            N.Vector3 across = N.Vector3.Normalize(N.Vector3.Cross(dir, MathF.Abs(dir.Y) > 0.9f ? N.Vector3.UnitX : N.Vector3.UnitY)), over = N.Vector3.Cross(dir, across);
            // How far ahead any of the structure lies, and how wide the straying shots have spread by there.
            float ahead = 0f;
            for (int c = 0; c < 8; c++) ahead = MathF.Max(ahead, N.Vector3.Dot(new N.Vector3((c & 1) == 0 ? lo.X : hi.X, (c & 2) == 0 ? lo.Y : hi.Y, (c & 4) == 0 ? lo.Z : hi.Z) - from, dir));
            float wide = ahead * MathF.Tan(most);
            int rings = (int)MathF.Ceiling(wide / 0.5f);
            if (Meets(dir)) return true;
            for (int r = 1; r <= rings; r++)
            {
                float off = most * r / rings;
                int n = Math.Max(8, (int)MathF.Ceiling(MathF.Tau * wide * r / rings / 0.5f));
                for (int i = 0; i < n; i++)
                {
                    float round = MathF.Tau * i / n;
                    if (Meets(dir * MathF.Cos(off) + (across * MathF.Cos(round) + over * MathF.Sin(round)) * MathF.Sin(off))) return true;
                }
            }
            bool Meets(N.Vector3 way)
            {
                foreach (var (min, max) in others)
                {
                    N.Vector3 gap = N.Vector3.Max(N.Vector3.Zero, N.Vector3.Max(min - from, from - max));
                    float near = MathF.Min(apart, MathF.Max(gap.X, MathF.Max(gap.Y, gap.Z)) - 0.01f);
                    if (Arcs.Through(from, way, min - new N.Vector3(near), max + new N.Vector3(near), out _, out _)) return true;
                }
                // Cell by cell along the line, from the bore out of the structure's box; a chunk with nothing in it in one step.
                if (!Arcs.Through(from, way, lo, hi, out float t, out float end)) return false;
                t = MathF.Max(0, t);
                while (t < end)
                {
                    N.Vector3 p = from + way * (t + 1e-4f);
                    Int3 cell = Int3.Round(p);
                    Int3 chunk = Structure.ChunkOf(cell);
                    bool any = s.Chunks.ContainsKey(chunk);
                    if (any && s.TryGetBlock(cell, out Int3 at, out _) && at != anchor) return true;
                    N.Vector3 c = any ? cell.ToVector3() : chunk.ToVector3() * Chunk.Size - new N.Vector3(0.5f);
                    Arcs.Through(from, way, any ? c - new N.Vector3(0.5f) : c, any ? c + new N.Vector3(0.5f) : c + new N.Vector3(Chunk.Size), out _, out float leaves);
                    t = MathF.Max(t + 1e-3f, leaves);
                }
                return false;
            }
        }
        return false;
    }
}
