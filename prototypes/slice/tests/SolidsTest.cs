using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Blocks collide by few boxes and are still met as drawn (T7.34): on a deck of every command chair, grav lift, teleporter and healing booth
/// look, a sleeper sits in each chair, gets up and walks round it, walks through every frame that is open to walk through and over what is no higher than a step, and a shot at a
/// piece's drawn parts stops where they are drawn, or goes by where there is nothing. On a fresh random world.
///
///   ../../.tools/godot/Godot_v4.7.2-stable_mono_win64_console.exe --headless --path . res://tests/SolidsTest.tscn
/// Args: --seed=N --type=TYPE
/// </summary>
public partial class SolidsTest : FocusScene
{
    protected override double WatchdogMinutes => 8;

    /// <summary>What a sleeper walks through, and along which of the look's own ways, as with a box a drawn part.</summary>
    static readonly string[] Through = { "grav-lift/a z", "grav-lift/a x", "grav-lift/b z", "grav-lift/b x", "teleporter/c z" };

    const int Apart = 8, Across = 4;

    protected override IEnumerable<int> Scenario()
    {
        var game = new Game.Game { Interactive = false, SkipIntro = true, World = World };
        AddChild(game);
        var drive = new Driver(game);
        var play = new Playthrough(game);
        foreach (int x in drive.UntilPlaying()) yield return x;
        game.Zone.Weather.Bridge.Calm = true;
        game.Zone.Wildlife.Frozen = true;
        Random rand = Rolls.Of(nameof(SolidsTest));
        Catalogue cat = game.Zone.Data.Catalogue;
        Vector3 site = play.FlatSpot(game.Start, 40f, span: 20f);

        var looks = new[] { "command-chair", "grav-lift", "teleporter", "healing-booth", "table-3x1x2", "comms-t3", "turret-flak" }.Select(cat.Type)
            .SelectMany(t => Enumerable.Range(0, Math.Max(1, t.Styles.Length)).Select(i => (Type: t, Style: i))).ToList();
        int rows = (looks.Count + Across - 1) / Across;
        var s = new Structure(cat) { Name = "Solids", Mode = CoreMode.Base };
        for (int x = -4; x <= Across * Apart; x++) for (int z = -4; z <= rows * Apart; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(-4, 1, -4), Building.Make(s, cat.CoreType), Claim.Sleepers);
        var stood = new List<(string Name, Int3 At, BlockType Look, Block Block, N.Vector3 Middle)>();
        for (int i = 0; i < looks.Count; i++)
        {
            var at = new Int3(i % Across * Apart, 1, i / Across * Apart);
            Block b = Building.Make(s, looks[i].Type, style: looks[i].Style);
            s.Set(at, b);
            BlockType look = s.LookOf(b);
            stood.Add(($"{looks[i].Type.Id}/{(char)('a' + looks[i].Style)}", at, look, b, at.ToVector3() + (look.Size.ToVector3() - N.Vector3.One) / 2f));
        }
        s.DirtyChunks.Clear();
        Vessel v = Vessel.SpawnBase(game.Zone, s, (site + Vector3.Up * 60f).ToNumerics(), rand.NextSingle() * MathF.Tau); // (above every tree's crown)
        game.Survivor.PlaceAboard(v, new N.Vector3(-3f, 1f, -2f));
        foreach (int x in drive.UntilSettled(30)) yield return x;

        // Shots: from anywhere round it at its drawn parts, and a line past them.
        foreach (var it in stood)
        {
            var drawn = Solids.Drawn(it.Look, it.Block).Select(d => new SolidBox(d.Min + it.At.ToVector3(), d.Max + it.At.ToVector3())).ToList();
            int shots = 0, met = 0, near = 0, past = 0, stopped = 0;
            // (Turned as the deck stands: the difference of two places far out in the world is a millimetre off each metre, and some parts are 7 mm thick.)
            Vector3 Turned(N.Vector3 way) => GalHack.Physics.MathX.Rotate(v.Body.InParentRotation, way).ToGodot();
            SolidBox round = drawn.Aggregate((a, b) => a.With(b));
            float worst = 0f;
            var others = new List<string>();
            for (int i = 0; i < 200; i++)
            {
                SolidBox part = drawn[rand.Next(drawn.Count)];
                // (2 cm in from its faces, or its middle where it is thinner: a line that only brushes a block's very edge is passed on by the game.)
                N.Vector3 mid = (part.Min + part.Max) * 0.5f, half = N.Vector3.Max((part.Max - part.Min) * 0.5f - new N.Vector3(0.02f), N.Vector3.Zero);
                N.Vector3 to = mid + half * (new N.Vector3(rand.NextSingle(), rand.NextSingle(), rand.NextSingle()) * 2f - N.Vector3.One);
                float turn = rand.NextSingle() * MathF.Tau;
                N.Vector3 from = it.Middle + new N.Vector3(MathF.Cos(turn) * 3.5f, 0.2f + rand.NextSingle() * 2.5f, MathF.Sin(turn) * 3.5f), way = N.Vector3.Normalize(to - from);
                shots++;
                if (!game.Zone.Look(v.ToWorld(from), Turned(way), 8f, Mask.ShotStop, out var hit)) { others.Add("nothing"); continue; }
                if (hit.Vessel != v || v.Structure.AnchorOf(hit.Cell) != it.At)
                {
                    others.Add(hit.Vessel == v ? $"{(v.Structure.Has(hit.Cell) ? v.Structure.TypeOf(v.Structure.Get(v.Structure.AnchorOf(hit.Cell))).Id : "no block")} at {hit.Cell}, {hit.Distance:F1} m from the shot's start" : hit.Vessel != null ? hit.Vessel.Structure.Name : $"{(hit.Rid.IsValid ? $"body {hit.Rid.Id} of {PhysicsServer3D.BodyGetShapeCount(hit.Rid)} shapes at {v.Body.InParentToLocal(hit.Point.ToNumerics()):F1}, the survivor being {game.Survivor.Body}" : "something")} {hit.Thing} {(hit.Collider as Node)?.Name} {hit.Distance:F1} m from the shot's start");
                    continue;
                }
                met++;
                N.Vector3 point = v.Body.InParentToLocal(hit.Point.ToNumerics());
                float off = MathF.Sqrt(drawn.Min(d => d.Off(point)));
                worst = MathF.Max(worst, off);
                if (off <= Solids.GapOf(it.Look) + 0.02f || Solids.Near(point, drawn, Solids.GapOf(it.Look))) near++;
            }
            if (others.Count > 0) GD.Print($"  ({it.Name}: {others.Count} shots met something else: {string.Join("; ", others.GroupBy(o => o).Select(g => $"{g.Count()} {g.Key}").Take(6))})");
            // By each of its four sides and over it, 5 cm off what is drawn of it.
            foreach (var (side, way) in new[]
            {
                (new N.Vector3(round.Max.X + 0.05f, 0, round.Min.Z - 2f), N.Vector3.UnitZ), (new N.Vector3(round.Min.X - 0.05f, 0, round.Min.Z - 2f), N.Vector3.UnitZ),
                (new N.Vector3(round.Min.X - 2f, 0, round.Max.Z + 0.05f), N.Vector3.UnitX), (new N.Vector3(round.Min.X - 2f, 0, round.Min.Z - 0.05f), N.Vector3.UnitX),
                (new N.Vector3(round.Min.X - 2f, round.Max.Y + 0.05f, it.Middle.Z), N.Vector3.UnitX)
            })
                for (int i = 0; i < 8; i++)
                {
                    N.Vector3 start = way.X > 0 && side.Y > 0 ? side : side with { Y = round.Min.Y + (round.Max.Y - round.Min.Y) * (0.05f + 0.9f * rand.NextSingle()) };
                    past++;
                    if (game.Zone.Look(v.ToWorld(start), Turned(way), 4.5f, Mask.ShotStop, out var hit) && hit.Vessel == v && v.Structure.AnchorOf(hit.Cell) == it.At) stopped++;
                }
            Check(met == shots && near == shots && stopped == 0, $"{it.Name}: a shot at what is drawn of it stops on it ({met} of {shots}, {worst * 100f:F0} cm off at most) and one past its side goes by ({past - stopped} of {past})");
        }

        // Its chairs: sat in, left, and walked round, close by.
        foreach (var it in stood.Where(p => p.Name.StartsWith("command-chair")))
        {
            game.Survivor.PlaceAboard(v, it.Middle with { Y = 1f } + new N.Vector3(0f, 0f, 1.8f));
            foreach (int x in drive.Wait(20)) yield return x;
            bool sat = game.Survivor.Sit(v, it.At);
            foreach (int x in drive.Wait(150)) yield return x;
            bool seated = game.Survivor.Seated == v;
            game.Survivor.StandUp();
            foreach (int x in drive.Wait(150)) yield return x;
            N.Vector3 beside = v.Body.InParentToLocal(game.Survivor.WorldFeet.ToNumerics());
            Check(sat && seated && game.Survivor.Seated == null && MathF.Abs(beside.Y - 0.5f) < 0.15f && (beside with { Y = 0f } - it.Middle with { Y = 0f }).Length() < 2.2f,
                $"{it.Name}: a sleeper sits in it and gets up on the deck beside it ({sat}, {seated}, then {beside:F2})");
            float hx = it.Look.Size.X / 2f + 0.45f, hz = it.Look.Size.Z / 2f + 0.45f;
            var round = new[] { (hx, hz), (-hx, hz), (-hx, -hz), (hx, -hz), (hx, hz) };
            game.Survivor.PlaceAboard(v, it.Middle with { Y = 1f } + new N.Vector3(hx, 0f, hz));
            foreach (int x in drive.Wait(20)) yield return x;
            int reached = 0;
            foreach (var (dx, dz) in round.Skip(1))
            {
                Vector3 to = v.ToWorld(it.Middle with { Y = 0.5f } + new N.Vector3(dx, 0f, dz));
                foreach (int x in drive.WalkStraight(to, 0.25f, 180)) yield return x;
                if (Flat(game.Survivor.WorldFeet, to) < 0.4f) reached++;
            }
            Check(reached == 4, $"{it.Name}: a sleeper walks round it, a hand's breadth off ({reached} of 4 corners reached)");
        }

        // What is open to walk through, along each of its two ways, and what is stepped over: anything no higher than a step, both ways.
        float step = game.Zone.Physics.Rules.Walking.StepHeight;
        var (through, open) = (new List<string>(), new List<string>());
        foreach (var it in stood.Where(p => !p.Name.StartsWith("command-chair")))
        {
            bool low = Solids.Drawn(it.Look, it.Block).Max(d => d.Max.Y) + 0.5f <= step; // (its lowest cell's middle is half a metre over the deck)
            foreach (bool along in new[] { true, false })
            {
                float half = (along ? it.Look.Size.Z : it.Look.Size.X) / 2f + 0.8f;
                N.Vector3 way = along ? N.Vector3.UnitZ : N.Vector3.UnitX;
                game.Survivor.PlaceAboard(v, it.Middle with { Y = 1f } - way * half);
                foreach (int x in drive.Wait(20)) yield return x;
                Vector3 to = v.ToWorld(it.Middle with { Y = 0.5f } + way * half);
                foreach (int x in drive.WalkStraight(to, 0.25f, 240)) yield return x;
                N.Vector3 end = v.Body.InParentToLocal(game.Survivor.WorldFeet.ToNumerics());
                string name = $"{it.Name} {(along ? "z" : "x")}";
                if (low || Through.Contains(name)) open.Add(name);
                if (Flat(game.Survivor.WorldFeet, to) < 0.4f && MathF.Abs(end.Y - 0.5f) < 0.2f) through.Add(name);
            }
        }
        GD.Print("  through: " + string.Join(", ", through.Select(t => $"\"{t}\"")));
        Check(through.SequenceEqual(open), $"a sleeper walks through every frame that is drawn open, and over what is no higher than a step ({through.Count} ways of {open.Count}; shut {string.Join(", ", open.Except(through))}; more {string.Join(", ", through.Except(open))})");
    }

    static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();
}
