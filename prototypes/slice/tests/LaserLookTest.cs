using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The salvage laser and the T3 mining laser in every style (T7.34; owner, 28 Dec: "A default, others as alts"), worked in the air over a fresh random
/// world. The beam the game draws leaves the middle of the lens drawn (read off its lit round face, not off what the look says) and passes the prongs with air
/// to spare, its lens and lit bar are of its colour in both modes, and it works as far past the front of its box as its rules say. Then an old file: one that names no style, or the T3's old one ("b", before
/// 23 Dec), has the look every laser takes now, A; the two others are written by their names and read back.
///
/// Run: tools/test.ps1 -Project prototypes/slice -Scene res://tests/LaserLookTest.tscn [-Extra '--seed=N','--type=TYPE']
/// </summary>
public partial class LaserLookTest : FocusScene
{
    protected override double WatchdogMinutes => 12;

    static readonly string[] Lasers = { "gun-salvage", "mining-laser-t3" };

    /// <summary>The least air between a beam and anything the look draws past its lens, m.</summary>
    const float Air = 0.05f;

    /// <summary>A laser's rig (<see cref="ToolHarmTest.Rig"/>) with the laser in one of its styles, its slot picked.</summary>
    internal static Vessel Rig(Game.Game game, string id, int style, Vector3 at, float heading, out Int3 laser)
    {
        Vessel v = ToolHarmTest.Rig(game, id, at, heading, out string key);
        Structure s = v.Structure;
        laser = s.Blocks().First(b => !b.block.IsFiller && s.TypeOf(b.block).Id == id).pos;
        s.Set(laser, Building.Make(s, s.Catalogue.Type(id), rot: s.Get(laser).Rot, style: style));
        v.ApplyEdits();
        v.Bar.Picked.Add(key);
        return v;
    }

    /// <summary>One tick of its slot held, at full power.</summary>
    internal static void Hold(Game.Game game, Vessel v)
    {
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        v.Bar.Fire(null, game.Arms, 1f / 60f, true, false);
    }

    /// <summary>What a look is drawn of, each piece apart.</summary>
    static IEnumerable<Part> Pieces(BlockType look) => look.Parts.Concat(look.Detail).SelectMany(p => p.Pieces ?? new List<Part> { p });

    /// <summary>A look's lens: its lit round face that looks out of its front.</summary>
    static bool IsLens(Part p, N.Vector3 front) => p.Style == PartStyle.Glow && p.Polygons.All(q => N.Vector3.Dot(q.Normal, front) > 0.999f) && p.Polygons.Sum(q => q.Points.Length) >= 12;

    static N.Vector3 Middle(Part p) => (p.Min + p.Max) * 0.5f;

    /// <summary>The nearest point of a triangle to a point.</summary>
    static Vector3 Nearest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 n = (b - a).Cross(c - a);
        if (n.LengthSquared() > 1e-14f)
        {
            n = n.Normalized();
            Vector3 q = p - n * n.Dot(p - a);
            if ((b - a).Cross(q - a).Dot(n) >= 0f && (c - b).Cross(q - b).Dot(n) >= 0f && (a - c).Cross(q - c).Dot(n) >= 0f) return q;
        }
        return new[] { (a, b), (b, c), (c, a) }.Select(e => Geometry3D.GetClosestPointToSegment(p, e.Item1, e.Item2)).MinBy(q => q.DistanceSquaredTo(p));
    }

    protected override IEnumerable<int> Scenario()
    {
        var game = new Game.Game { Interactive = false, SkipIntro = true, World = World };
        AddChild(game);
        var drive = new Driver(game);
        var play = new Playthrough(game);
        foreach (int x in drive.UntilPlaying()) yield return x;
        game.Zone.Weather.Bridge.Calm = true;
        game.Zone.Wildlife.Frozen = true;
        Vector3 site = play.FlatSpot(game.Start, 40f, span: 20f);
        game.Survivor.PlaceOutside((site + new Vector3(12f, 0.3f, 8f)).ToNumerics());
        foreach (int x in drive.UntilSettled()) yield return x;
        Catalogue cat = game.Zone.Data.Catalogue;
        foreach (string id in Lasers)
            for (int style = 0; style < cat.Type(id).StyleCount; style++)
            {
                Vessel v = Rig(game, id, style, site + Vector3.Up * 40f, 0f, out Int3 at); // (over any tree or rise within its reach)
                for (int t = 0; t < 120; t++) { Hold(game, v); yield return 0; }
                Structure s = v.Structure;
                Block b = s.Get(at);
                BlockType look = s.LookOf(b);
                string name = $"the {id}'s {look.StyleName.ToLowerInvariant()}";
                if (game.Arms.Flashes.DrawnBeam((v, at)) is not var (from, to, thick)) throw new InvalidOperationException($"SET-UP MISS: {name}: no beam drawn");

                // Its lens as drawn: the lit round face that looks out of its front. All of it in the world, in metres.
                Vector3 World(N.Vector3 p) => v.ToWorld(s.PointOf(at, b, p) * s.Grid.CellSize);
                N.Vector3 front = look.Front.Value.Normal();
                Part disc = Pieces(look).Single(p => p.Shows(b) && IsLens(p, front));
                N.Vector3 middle = (disc.Min + disc.Max) * 0.5f;
                Vector3 lens = World(middle), face = World(middle + front * (0.5f - N.Vector3.Dot(middle, front))), way = (face - lens).Normalized();
                float off = from.DistanceTo(lens);
                Check(off < 0.01f, $"{name}: its beam leaves the middle of its lens ({off * 100f:F1} cm off it, the lens {lens.DistanceTo(face):F2} m behind its front)");

                // The beam's line from the lens to the front of its box, against every solid piece that stands past the lens.
                Vector3 line = (to - from).Normalized(), start = from - line * (from - lens).Dot(way), end = start + line * lens.DistanceTo(face);
                var prongs = Pieces(look).Where(p => p.Style != PartStyle.Glow && p.Polygons.Any(q => q.Points.Any(c => (World(c) - lens).Dot(way) > 0.001f))).ToList();
                float near = float.PositiveInfinity;
                foreach (Vector3[] q in prongs.SelectMany(p => p.Polygons).Select(q => q.Points.Select(World).ToArray()))
                    for (int i = 1; i + 1 < q.Length; i++)
                        for (int k = 0; k <= 100; k++)
                        {
                            Vector3 p = start.Lerp(end, k / 100f);
                            near = MathF.Min(near, p.DistanceTo(Nearest(p, q[0], q[i], q[i + 1])));
                        }
                Check(prongs.Count >= 2 && near - thick >= Air, $"{name}: its beam passes clear of its prongs ({(near - thick) * 100f:F1} cm of air to the nearest of {prongs.Count} pieces past its lens; the beam {thick * 200f:F1} cm thick)");

                float reach = game.Zone.Data.Rules.Working[id].Reach, far = (to - face).Dot(way);
                Check(MathF.Abs(far - reach) < 0.02f, $"{name}: with nothing in its way it reaches as far past the front of its box as its rules say ({far:F2} m of {reach:F0})");
                game.Zone.Remove(v);
                foreach (int x in drive.Wait(5)) yield return x;
            }

        // The lens and the lit bar before it, in the colour of the beam the game draws, in each mode, of every laser that mines and repairs (T7.34).
        foreach (string id in cat.Types.Skip(1).Select(t => t.Id).Where(i => game.Zone.Data.Rules.Working.TryGetValue(i, out var part) && part.Beam && part.Repair > 0))
            for (int style = 0; style < cat.Type(id).StyleCount; style++)
            {
                Vessel v = Rig(game, id, style, site + Vector3.Up * 40f, 0f, out Int3 at);
                foreach (bool repair in new[] { false, true })
                {
                    v.FlagBlocks(t => t.Id == id, BlockFlags.Alt, repair, _ => false); // (as its slot's mode does)
                    BlockType look = v.Structure.LookOf(v.Structure.Get(at));
                    N.Vector3 front = look.Front.Value.Normal();
                    Color[] Lit()
                    {
                        Block b = v.Structure.Get(at);
                        var lit = Pieces(look).Where(p => p.Style == PartStyle.Glow && p.Shows(b)).ToList();
                        N.Vector3 lens = Middle(lit.Single(p => IsLens(p, front)));
                        return lit.Where(p => (Middle(p) - lens) is var d && N.Vector3.Dot(d, front) is > -0.005f and var on && (d - front * on).Length() < 0.005f).Select(p => ChunkMesher.Rgb(p.Finish.Color.Value)).ToArray();
                    }
                    Color[] still = Lit(); // (at once, before it works)
                    for (int t = 0; t < 120; t++) { Hold(game, v); yield return 0; }
                    if (game.Arms.Flashes.DrawnBeamColour((v, at)) is not Color beam) throw new InvalidOperationException($"SET-UP MISS: the {id}'s {look.StyleName}: no beam drawn");
                    Check(still.Length >= 1 && still.Concat(Lit()).All(c => c.IsEqualApprox(beam)),
                        $"its lens and the bar before it are its beam's colour, from the switch on: the {id}'s {look.StyleName.ToLowerInvariant()}, {(repair ? "repairing" : "mining")} (beam {beam.ToHtml(false)}, {string.Join(" ", still.Select(c => c.ToHtml(false)))})");
                }
                game.Zone.Remove(v);
                foreach (int x in drive.Wait(5)) yield return x;
            }

        // Files: what an old one names, and what each style is written as.
        Structure old = Blueprint.Load(Old, cat, out List<string> errors);
        string Worn(Structure s, int x) => s != null && s.TryGet(new Int3(x, 1, 0), out Block b) ? $"{s.TypeOf(b).Id} {s.LookOf(b).StyleId} ({s.LookOf(b).Look})" : "-";
        int[] places = { -8, -6, -2, 2, 6 };
        string[] want = { "gun-salvage a (salvage-sealed)", "mining-laser-t3 a (laser-blades)", "mining-laser-t3 a (laser-blades)", "mining-laser-t3 rails (laser-rails)", "gun-salvage jaws (salvage-jaws)" };
        string[] read = places.Select(x => Worn(old, x)).ToArray(), again = places.Select(x => Worn(old == null ? null : Blueprint.Load(Blueprint.Save(old), cat, out _), x)).ToArray();
        Check(errors.Count == 0 && read.SequenceEqual(want) && again.SequenceEqual(want),
            $"a laser in an old file, naming no style or the T3's old one, wears A, and the others go by their names, written and read back: {string.Join(", ", read)}{(again.SequenceEqual(read) ? "" : $"; read back {string.Join(", ", again)}")} ({string.Join("; ", errors)})");
        game.QueueFree();
        yield return 0;
    }

    /// <summary>A deck with a salvage laser and a T3 as files name them that never heard of a style, a T3 in the style it wore from 12 to 23 Dec, and one of each new one.</summary>
    const string Old = @"schema galhack.blueprint
version 1
name ""Old lasers""
grid 1m
block -9..9 0 0..6 iron-plated
block -9..9 1..3 5 iron-plated
block 9 1 6 core
block -8 1 0 gun-salvage
block -6 1 0 mining-laser-t3
block -2 1 0 mining-laser-t3 b
block 2 1 0 mining-laser-t3 rails
block 6 1 0 gun-salvage jaws
";
}
