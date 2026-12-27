using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The shield bubbles (F32, the owner's rules of 21 Dec): one round each generator, a sphere or an oval along one of its craft's axes, its
/// size power.json's; what crosses one from outside is that bubble's, all of it, even a round that breaks it, and what starts inside it or
/// lies outside every one is not; shot to nothing it bursts, breaking its own generator alone; two whose edges meet both burst, growing or
/// standing; and one wholly inside another lives.
/// </summary>
public partial class PowerTest
{
    /// <summary>A hit as a shot's that comes from outside: what its first bubble, if any, leaves of it lands on the block.</summary>
    static void Struck(Vessel v, Int3 at, float damage)
    {
        N.Vector3 point = v.ToWorld(StructureBridge.CellCenter(v.Structure, at)).ToNumerics();
        if (v.Power.Bubbles.FirstOrDefault(b => b.Up) is { } bubble) damage = v.Hits.Absorb(bubble, damage, point);
        v.Hits.Shot(at, point, N.Vector3.UnitY, damage, DamageType.Kinetic);
    }

    /// <summary>
    /// Which bubbles' edges meet, and which lie one inside the other, against the test's own sum (<see cref="Span"/>): pairs of any size, turn
    /// and place, then pairs all but touching, from outside and from inside, a gap or a bite of a few centimetres between their surfaces. All
    /// from the run's seed; one told wrong is printed whole. The game reckons in floats, so a pair within a millimetre of touching isn't judged.
    /// </summary>
    void Edges()
    {
        GD.Print("-- shield bubbles: where edges meet --");
        var rng = Rolls.Of(nameof(Edges));
        float F(float lo, float hi) => lo + rng.NextSingle() * (hi - lo);
        N.Quaternion Turn() => N.Quaternion.Normalize(new(F(-1, 1), F(-1, 1), F(-1, 1), F(-1, 1)));
        // A ball or an oval along one axis, as a generator is set.
        N.Vector3 Half()
        {
            float r = F(4f, 40f), n = 0.6f * r;
            return rng.Next(4) switch { 0 => new(r, r, r), 1 => new(r, n, n), 2 => new(n, r, n), _ => new(n, n, r) };
        }
        N.Vector3 Middle() => new(F(-40, 40), F(-40, 40), F(-40, 40));
        const int Pairs = 20000;
        const double Told = 0.001; // m
        int wrong = 0, met = 0, clear = 0, inside = 0, close = 0;
        void Judge(in Ovaloid a, in Ovaloid b)
        {
            // From b's surface to a's, along the way out of a's middle: under 0 inside a. Edges meet where one point is in and another out.
            var (near, far) = Span(a, b);
            double wide = Math.Max(a.Half.X, Math.Max(a.Half.Y, a.Half.Z));
            if (Math.Abs(near - 1) * wide < Told || Math.Abs(far - 1) * wide < Told) { close++; return; }
            bool meets = near < 1 && far > 1, nested = far < 1 || near > 1 && b.Holds(a.Centre);
            if (meets) met++;
            else if (nested) inside++;
            else clear++;
            bool ab = a.Meets(b), ba = b.Meets(a), within = a.Nested(b), around = b.Nested(a);
            if (ab == meets && ba == meets && within == nested && around == nested) return;
            if (wrong++ < 5)
                GD.Print($"   told wrong: {Whole(a)} and {Whole(b)}: the game says they {(ab ? "meet" : "don't meet")} ({(ba ? "meet" : "don't meet")} asked the other way), one inside the other {within} ({around}); the test's sum says the second's surface runs from {near:R} to {far:R} of the way from the first's middle to its surface, so they {(meets ? "meet" : nested ? "lie one inside the other" : "are clear of each other")}");
        }
        for (int i = 0; i < Pairs; i++) Judge(new(Middle(), Turn(), Half()), new(Middle(), Turn(), Half()));
        (int anyMet, int anyClear, int anyInside) = (met, clear, inside);
        (met, clear, inside) = (0, 0, 0);
        for (int i = 0; i < Pairs; i++)
        {
            // The second set against a point of the first's surface, its own surface facing the same way there (inside) or the other (outside).
            Ovaloid a = new(Middle(), Turn(), Half());
            N.Quaternion turn = i % 4 < 2 ? Turn() : a.Turn; // (one craft's bubbles stand square to each other)
            N.Vector3 half = Half(), point = a.Centre + N.Vector3.Transform(N.Vector3.Normalize(new(F(-1, 1), F(-1, 1), F(-1, 1))) * a.Half, a.Turn), way = a.Out(point);
            bool from = i % 2 == 0; // outside
            float gap = F(0.002f, 0.05f) * (rng.Next(2) == 0 ? 1f : -1f);
            N.Vector3 facing = N.Vector3.Transform(from ? -way : way, N.Quaternion.Conjugate(turn)), on = facing * half;
            Judge(a, new(point + way * (from ? gap : -gap) - N.Vector3.Transform(on * half / on.Length(), turn), turn, half));
        }
        Check(wrong == 0 && anyMet > 0 && anyClear > 0 && anyInside > 0 && met > 0 && clear > 0 && inside > 0,
            $"which bubbles' edges meet, and which lie one inside the other: {wrong} told wrong of {Pairs} pairs of any size, turn and place ({anyMet} meet, {anyClear} are clear, {anyInside} one inside the other) and {Pairs} within 5 cm of touching ({met}, {clear} and {inside}); {close} within a millimetre of it not judged");
    }

    /// <summary>A bubble, to the last digit.</summary>
    static string Whole(in Ovaloid o) => FormattableString.Invariant($"a bubble at ({o.Centre.X:R}, {o.Centre.Y:R}, {o.Centre.Z:R}) turned ({o.Turn.X:R}, {o.Turn.Y:R}, {o.Turn.Z:R}, {o.Turn.W:R}), its radii {o.Half.X:R}, {o.Half.Y:R} and {o.Half.Z:R} m");

    /// <summary>
    /// The nearest and the farthest point of <paramref name="b"/>'s surface from <paramref name="a"/>'s middle, as shares of the way out to
    /// <paramref name="a"/>'s surface: by search, in doubles, apart from the game's own reckoning. A net of points over the surface, then from
    /// the best of each eighth of it, step by step to where no step does better (a net alone missed a small bubble's touch between its points).
    /// </summary>
    static (double Near, double Far) Span(in Ovaloid a, in Ovaloid b)
    {
        static (double X, double Y, double Z) Turned(N.Quaternion q, double x, double y, double z)
        {
            double tx = 2 * (q.Y * z - q.Z * y), ty = 2 * (q.Z * x - q.X * z), tz = 2 * (q.X * y - q.Y * x);
            return (x + q.W * tx + q.Y * tz - q.Z * ty, y + q.W * ty + q.Z * tx - q.X * tz, z + q.W * tz + q.X * ty - q.Y * tx);
        }
        // A way out of b's middle to its surface point, seen with a as a ball of radius 1: c + x u.X + y u.Y + z u.Z.
        N.Quaternion back = N.Quaternion.Conjugate(a.Turn);
        N.Vector3 h = a.Half;
        (double X, double Y, double Z) Seen((double X, double Y, double Z) p)
        {
            var q = Turned(back, p.X, p.Y, p.Z);
            return (q.X / h.X, q.Y / h.Y, q.Z / h.Z);
        }
        var c = Seen(((double)b.Centre.X - a.Centre.X, (double)b.Centre.Y - a.Centre.Y, (double)b.Centre.Z - a.Centre.Z));
        var x = Seen(Turned(b.Turn, b.Half.X, 0, 0));
        var y = Seen(Turned(b.Turn, 0, b.Half.Y, 0));
        var z = Seen(Turned(b.Turn, 0, 0, b.Half.Z));
        double Away(in (double X, double Y, double Z) u)
        {
            double px = c.X + x.X * u.X + y.X * u.Y + z.X * u.Z, py = c.Y + x.Y * u.X + y.Y * u.Y + z.Y * u.Z, pz = c.Z + x.Z * u.X + y.Z * u.Y + z.Z * u.Z;
            return px * px + py * py + pz * pz;
        }
        static (double X, double Y, double Z) Unit(double ux, double uy, double uz)
        {
            double l = Math.Sqrt(ux * ux + uy * uy + uz * uz);
            return (ux / l, uy / l, uz / l);
        }
        double Best(double sign)
        {
            Span<double> top = stackalloc double[8];
            Span<(double X, double Y, double Z)> from = stackalloc (double, double, double)[8];
            top.Fill(double.PositiveInfinity);
            foreach (var u in Net)
            {
                int part = (u.X < 0 ? 1 : 0) | (u.Y < 0 ? 2 : 0) | (u.Z < 0 ? 4 : 0);
                double d = sign * Away(u);
                if (d < top[part]) (top[part], from[part]) = (d, u);
            }
            double best = double.PositiveInfinity;
            for (int part = 0; part < 8; part++)
            {
                var u = from[part];
                double at = top[part];
                for (double step = 0.25; step > 1e-7;)
                {
                    // Eight ways across the surface from here.
                    var s = Math.Abs(u.X) < 0.6 ? Unit(0, u.Z, -u.Y) : Unit(-u.Z, 0, u.X);
                    (double X, double Y, double Z) t = (u.Y * s.Z - u.Z * s.Y, u.Z * s.X - u.X * s.Z, u.X * s.Y - u.Y * s.X);
                    var next = u;
                    double least = at;
                    for (int k = 0; k < 8; k++)
                    {
                        var (sin, cos) = Math.SinCos(k * Math.PI / 4);
                        (cos, sin) = (cos * step, sin * step);
                        var to = Unit(u.X + cos * s.X + sin * t.X, u.Y + cos * s.Y + sin * t.Y, u.Z + cos * s.Z + sin * t.Z);
                        double d = sign * Away(to);
                        if (d < least) (least, next) = (d, to);
                    }
                    if (least < at) (at, u) = (least, next);
                    else step *= 0.5;
                }
                best = Math.Min(best, at);
            }
            return Math.Sqrt(sign * best);
        }
        return (Best(1), Best(-1));
    }

    /// <summary>200 points spread evenly over a ball.</summary>
    static readonly (double X, double Y, double Z)[] Net = Enumerable.Range(0, 200).Select(i =>
    {
        double y = 1 - (i + 0.5) / 100, r = Math.Sqrt(1 - y * y), a = i * Math.PI * (3 - Math.Sqrt(5));
        return (r * Math.Cos(a), y, r * Math.Sin(a));
    }).ToArray();

    /// <summary>A keel of plates along z, held in the air, with shield generators at places along it: enough bank to raise them all.</summary>
    public static Vessel Keel(Game.Game game, Vector3 at, int length, params (string Id, int Z)[] shields)
    {
        var blocks = new List<string> { $"0 0 1..{length} iron-plated", "-1 0 0 container-t1", "1 0 0 generator-t1" };
        blocks.AddRange(shields.Select(s => $"0 1 {s.Z} {s.Id}"));
        blocks.AddRange(Enumerable.Range(0, 3).Select(i => $"{-4 - 3 * i} 0 0 capacitor-t2"));
        Vessel v = Vessel.SpawnBase(game.Zone, TestRows.Ours(Build(GameData.Shared, blocks.ToArray())), at.ToNumerics(), 0f);
        v.Storage.Add("fold-crystal", 8);
        v.Power.ChargeMJ = v.Power.CapacityMJ; // STAGING: charged
        return v;
    }

    /// <summary>A round of so much harm to a block, flying straight down at one of its plates from so far over it.</summary>
    IEnumerable<int> Round(Vessel v, Int3 plate, float over, float harm, Action each = null)
    {
        WeaponDef d = _game.Arms.Table.All.First(w => w.Delivery == Delivery.Bolt && w.Blast == null && w.Bounce == null && w.Arc == null && w.Homing == null && w.Swarm == null && w.Blocks > 0f && w.Speed > 60f);
        N.Vector3 at = v.ToWorld(StructureBridge.CellCenter(v.Structure, plate)).ToNumerics(), from = at + N.Vector3.UnitY * over;
        int slot = _game.Arms.Pool.Spawn(d, 0, from, -N.Vector3.UnitY * d.Speed, harm / d.Blocks);
        for (int t = 0; t < 120 && _game.Arms.Pool.Shots[slot].Live; t++)
        {
            each?.Invoke();
            yield return 0;
        }
        for (int t = 0; t < 2; t++)
        {
            each?.Invoke();
            yield return 0;
        }
    }

    /// <summary>Where a line from far outside its middle, along one of its structure's directions, goes into a bubble: how far from its middle, metres (the test shots meet bubbles by).</summary>
    static float Reach(Vessel v, ShieldBubble b, N.Vector3 way)
    {
        N.Vector3 centre = v.Body.InParentPoint(b.Centre), dir = N.Vector3.Normalize(N.Vector3.Transform(way, v.Body.InParentRotation));
        N.Vector3 from = centre + dir * 200f;
        return Shields.At(v, b).Enters(from, centre, out float share) ? 200f * (1f - share) : -1f;
    }

    static string Said(Vessel v) => v.Power.Bubbles.Count == 0 ? "none" : string.Join("+", v.Power.Bubbles.Select(b => $"{b.Health:P0} {b.Grown:P0} grown{(b.Fried ? " burst" : "")}"));

    static readonly N.Vector3[] Ways = (from x in new[] { -1, 0, 1 } from y in new[] { -1, 0, 1 } from z in new[] { -1, 0, 1 } where x != 0 || y != 0 || z != 0 select new N.Vector3(x, y, z)).ToArray();

    int Shatters => _game.Arms.Sounds.PlayedShared[(int)CombatSound.Shatter];

    IEnumerable<int> Bubbles(GameData data)
    {
        GD.Print("-- shield bubbles --");
        const string T1 = "shield-t1";
        ShieldBlock figures = data.Power.Shields[T1];
        float r = (float)figures.Reach, across = (float)data.Power.ShieldAcross * r;
        Vector3 site = _game.Survivor.WorldFeet + Vector3.Up * 120f; // (clear of the ground, its trees and each other)
        Vessel v = Keel(_game, site, 40, (T1, 4), (T1, 36));
        StructurePower p = v.Power;
        Structure s = v.Structure;
        foreach (int x in _drive.Wait(30)) yield return x;
        ShieldBubble fore = p.Bubbles[0], aft = p.Bubbles[1];
        double young = fore.Grown;
        // Its size a third and two thirds of the way through its grow time, measured by where shots from outside meet it.
        var eased = new List<(double At, float Reach)>();
        foreach (double third in new[] { 1 / 3.0, 2 / 3.0 })
        {
            for (int t = 0; t < 600 && fore.Grown < third; t++) yield return 0;
            eased.Add((fore.Grown, Reach(v, fore, N.Vector3.UnitX)));
        }
        Check(eased.All(e => MathF.Abs(e.Reach / r - (float)(1 - Math.Pow(1 - e.At, 3))) < 0.02f) && eased[0].Reach > 0.6f * r,
            $"it grows fast at first and slows to its full size: {string.Join(", then ", eased.Select(e => $"{e.Reach / r:P0} of it {e.At:P0} of the way through its {data.Power.ShieldGrowSeconds:F0} s"))}");
        foreach (int x in _drive.Wait((int)(60 * data.Power.ShieldGrowSeconds) + 10)) yield return x;
        float[] round = Ways.Select(w => Reach(v, fore, w)).ToArray();
        Check(young is > 0 and < 0.5 && fore.Grown == 1 && aft.Grown == 1 && fore.Shape == ShieldShape.Sphere && round.All(d => MathF.Abs(d - r) < 0.05f),
            $"each of two generators throws its own bubble, {young:P0} grown half a second on and whole after {data.Power.ShieldGrowSeconds:F0} s: new, a sphere, met by shots from outside {round.Min():F2} to {round.Max():F2} m from its generator in {Ways.Length} directions");
        ShieldShell[] shells = v.Drawn.GetChildren().OfType<ShieldShell>().ToArray();
        Check(shells.Length == 2 && shells.All(h => h.Visible && h.Scale.IsEqualApprox(h.Bubble.Half.ToGodot()) && h.Position.IsEqualApprox(h.Bubble.Centre.ToGodot())), "each is drawn round its generator at the size it stops shots at");
        Harness.Gathered(_game);

        // Its shape is its generator's setting: an oval along each of the structure's three axes in turn, and kept in its blueprint.
        Int3 gen = fore.Cell;
        foreach (var (shape, axis) in new[] { (ShieldShape.OvalX, N.Vector3.UnitX), (ShieldShape.OvalY, N.Vector3.UnitY), (ShieldShape.OvalZ, N.Vector3.UnitZ) })
        {
            p.ShieldHp = p.ShieldMaxHp * 0.8; // STAGING: up, short of its most
            double had = p.BubbleAt(gen).Hp;
            p.SetShape(gen, shape);
            v.ApplyEdits();
            foreach (int x in _drive.Wait(20)) yield return x;
            ShieldBubble now = p.BubbleAt(gen);
            double regrown = now.Grown, kept = now.Hp;
            foreach (int x in _drive.Wait((int)(60 * data.Power.ShieldGrowSeconds) + 10)) yield return x;
            N.Vector3 side = axis == N.Vector3.UnitY ? N.Vector3.UnitX : N.Vector3.UnitY, other = N.Vector3.Cross(axis, side);
            float along = MathF.Min(Reach(v, now, axis), Reach(v, now, -axis)), wide = MathF.Max(Reach(v, now, side), Reach(v, now, other));
            Structure back = Blueprint.Load(Blueprint.Save(s), s.Catalogue, out List<string> errors);
            Check(now != fore && now.Shape == shape && regrown is > 0 and < 0.5 && kept >= had && MathF.Abs(along - r) < 0.05f && MathF.Abs(wide - across) < 0.05f
                    && errors.Count == 0 && back.RecordAt(gen).Shield == shape && Shields.ShellOf(v, now).Scale.IsEqualApprox(now.Half.ToGodot()),
                $"its generator set to {ShieldShapes.Name(shape).ToLowerInvariant()}: grown out again from it ({regrown:P0} a third of a second on) keeping its hit points, met by shots {along:F2} m out along that axis and {wide:F2} m across, drawn so, and set so in its blueprint ({string.Join("; ", errors)})");
            fore = now;
        }
        p.SetShape(gen, ShieldShape.Sphere);
        v.ApplyEdits();
        foreach (int x in _drive.Wait((int)(60 * data.Power.ShieldGrowSeconds) + 10)) yield return x;
        fore = p.BubbleAt(gen);

        // Its look shows its health: drained by hits, it thins in step.
        ShieldShell shell = Shields.ShellOf(v, fore);
        N.Vector3 top = v.Body.InParentPoint(fore.Centre + N.Vector3.UnitY * r);
        var seen = new List<(double Health, float Shown)>();
        foreach (double left in new[] { 1.0, 0.5, 0.05 })
        {
            p.ShieldHp = p.ShieldMaxHp; // STAGING: whole, then drained by hits to so much
            v.Hits.Absorb(fore, (float)(fore.Block.Hp * (1 - left)), top);
            // (Its look is set once a drawn frame, and a slow machine goes several ticks between two.)
            for (ulong drawn = Engine.GetProcessFrames(); Engine.GetProcessFrames() < drawn + 2;) yield return 0;
            seen.Add((fore.Health, (float)((ShaderMaterial)shell.MaterialOverride).GetShaderParameter("health")));
        }
        Check(seen[0].Shown > seen[1].Shown && seen[1].Shown > seen[2].Shown && seen[2].Shown > 0f && seen.All(h => MathF.Abs(h.Shown - (0.12f + 0.88f * (float)h.Health)) < 0.01f),
            $"its look follows its health, drained by hits: at {string.Join(", ", seen.Select(h => $"{h.Health:P0} health {h.Shown:P0} of its look"))}");

        // Switched off it isn't burst: it fades, no white, no shattering.
        int heard = Shatters;
        bool white = false;
        int sharded = 0;
        v.SetSystem(StructureBar.Shields, false);
        int frames = 0;
        for (; frames < 120 && GodotObject.IsInstanceValid(shell) && !shell.IsQueuedForDeletion(); frames++)
        {
            white |= shell.Flashing;
            sharded = Math.Max(sharded, Shards.Flying);
            yield return 0;
        }
        Check(frames is > 10 and < 60 && !white && Shatters == heard && !s.Get(gen).Broken,
            $"switched off, it isn't burst: it fades out in {frames / 60f:F2} s, never white, no shattering heard ({Shatters - heard}), its generator whole");
        Check(sharded == 0 && !Shards.Drawn, $"switched off, it never breaks into shards: {sharded} flew as it faded");
        v.SetSystem(StructureBar.Shields, true);
        foreach (int x in _drive.Wait((int)(60 * data.Power.ShieldGrowSeconds) + 10)) yield return x;
        fore = p.BubbleAt(gen);

        p.ShieldHp = p.ShieldMaxHp; // STAGING: full
        Int3 under = new(0, 0, 8), between = new(0, 0, 20);
        float plate = s.Get(under).Hp;
        foreach (int x in Round(v, under, 40f, 100f)) yield return x;
        Check(fore.Hp < figures.Hp && aft.Hp == figures.Hp && s.Get(under).Hp == plate, $"a round at a plate under the first: that bubble takes it ({figures.Hp - fore.Hp:F0} down, already building up), the other and the plate untouched");
        foreach (int x in Round(v, between, 40f, 100f)) yield return x;
        Check(!s.Has(between) || s.Get(between).Hp < plate, "one at a plate between them, outside both: it hits the plate");
        foreach (int x in Round(v, under, 4f, 100f)) yield return x;
        Check(!s.Has(under) || s.Get(under).Hp < plate, "one fired from inside the first bubble at the same plate: it hits it");

        Int3 near = new(0, 0, 10);
        shell = Shields.ShellOf(v, fore);
        heard = Shatters;
        int flashFrames = 0;
        bool gone = false;
        // Half as much again as the bubble holds: a round's harm falls with its speed as it flies (its row's "spent"), so one given only
        // 100 more than the bubble's 8000 met it with 7995 and left it standing on 5.
        foreach (int x in Round(v, near, 40f, 1.5f * (float)figures.Hp, () => { if (GodotObject.IsInstanceValid(shell) && shell.Flashing) flashFrames++; }))
            yield return x;
        for (int t = 0; t < 20 && !gone; t++)
        {
            gone = !GodotObject.IsInstanceValid(shell) || shell.IsQueuedForDeletion();
            if (!gone && shell.Flashing) flashFrames++;
            yield return 0;
        }
        bool flashed = flashFrames > 0;
        int shattered = Shatters - heard;
        Vector3 mid = v.ToWorld(fore.Centre);
        int flew = 0, faded = 0;
        float far = 0f;
        for (; faded < 120 && (Shards.Flying > 0 || flew == 0); faded++)
        {
            flew = Math.Max(flew, Shards.Flying);
            far = MathF.Max(far, Shards.Farthest(mid));
            yield return 0;
        }
        Int3 first = fore.Cell, last = aft.Cell;
        Check(s.Get(first).Broken && !s.Get(last).Broken && p.Bubbles.Count == 1 && p.ShieldUp && s.Get(near).Hp == plate,
            $"one past what the first holds takes it to nothing and stops there: its generator breaks, the plate behind it untouched ({s.Get(near).Hp:F0} of {plate:F0}); the second bubble holds");
        Check(flashed && flashFrames <= 10 && gone && shattered == 1, $"shot down, it bursts: white for {flashFrames} frame(s), then gone ({(gone ? "gone" : "still drawn")}), and the shattering heard {shattered} time(s)");
        Check(flew == ShieldShards.PerBurst && far > r * 1.2f && Shards.Flying == 0 && !Shards.Drawn && faded <= 60 * ShieldShards.Life + 20,
            $"shot down, it breaks into shards: {flew} fly out from where it stood, the farthest {far:F1} m from its middle ({r:F0} m its radius), all gone {faded / 60f:F2} s on, their mesh freed ({(Shards.Drawn ? "STILL DRAWN" : "freed")})");
        foreach (var (id, n) in v.Hits.RepairBill(first)) v.Storage.Add(id, n);
        v.Hits.Repair(first);
        foreach (int x in _drive.Wait(30)) yield return x;
        Check(p.BubbleAt(first) is { Up: true, Grown: < 1 }, "repaired, its bubble grows out again from nothing");
        _game.Zone.Remove(v);

        // Too close together, two burst as they grow, each flashing white with the shattering.
        v = Keel(_game, site, 40, (T1, 4), (T1, 24));
        heard = Shatters;
        var whites = new HashSet<ShieldShell>();
        int together = 0;
        for (int t = 0; t < 240; t++)
        {
            foreach (ShieldShell h in v.Drawn.GetChildren().OfType<ShieldShell>()) if (h.Flashing) whites.Add(h);
            together = Math.Max(together, Shards.Flying);
            yield return 0;
        }
        Check(v.Structure.Blocks().Count(b => v.Structure.TypeOf(b.block).Function == "shield" && b.block.Broken) == 2 && !v.Power.ShieldUp, "two generators 20 m apart on one keel: their bubbles' edges meet as they grow, and both generators fry");
        Check(whites.Count == 2 && Shatters - heard == 2 && v.Drawn.GetChildren().OfType<ShieldShell>().All(h => h.IsQueuedForDeletion()),
            $"touching, both burst where they are seen: {whites.Count} flashed white and are gone, the shattering heard {Shatters - heard} time(s)");
        Check(together == 2 * ShieldShards.PerBurst, $"touching, both break into shards: {together} in the air at once, {ShieldShards.PerBurst} each");
        _game.Zone.Remove(v);
        v = Keel(_game, site, 40, ("shield-t2", 20));
        foreach (int x in _drive.Wait(240)) yield return x;
        Vessel within = Keel(_game, site + new Vector3(0f, -8f, 20f), 4, (T1, 2));
        foreach (int x in _drive.Wait(240)) yield return x;
        bool Whole(Vessel of) => of.Power.Bubbles.Count == 1 && of.Power.Bubbles[0] is { Up: true, Grown: 1 };
        Check(Whole(v) && Whole(within), "a craft's Shield T1 switched on wholly inside a bigger craft's Shield T2 bubble: no edges meet, and both hold");

        // The bigger one switched on round the one inside, and both brought back after their power goes: neither bursts.
        v.SetSystem(StructureBar.Shields, false);
        foreach (int x in _drive.Wait(30)) yield return x;
        v.SetSystem(StructureBar.Shields, true);
        foreach (int x in _drive.Wait(60)) yield return x;
        double through = v.Power.Bubbles.Count == 1 ? v.Power.Bubbles[0].Grown : 0;
        foreach (int x in _drive.Wait(180)) yield return x;
        Check(through is > 0 and < 1 && Whole(v) && Whole(within), $"the bigger craft's shield switched off and on round the smaller one's: it grows out through that bubble ({through:P0} grown a second on) and both hold");
        foreach (Vessel of in new[] { v, within }) of.Power.ChargeMJ = of.Power.CapacityMJ; // STAGING: charged again (regrowing a T2 twice drains a bank)
        (v.PowerOn, within.PowerOn) = (false, false);
        foreach (int x in _drive.Wait(30)) yield return x;
        bool down = !v.Power.ShieldUp && !within.Power.ShieldUp;
        (v.PowerOn, within.PowerOn) = (true, true);
        foreach (int x in _drive.Wait(240)) yield return x;
        Check(down && Whole(v) && Whole(within), $"both craft's power cut and back: both bubbles grow again from nothing, the one through the other, and both hold ({(down ? "down" : "NOT DOWN")} with the power cut; the bigger {Said(v)}, the smaller {Said(within)})");

        // And on two structures: another comes up touching the bigger one's edge: both burst; the one inside the bigger one stands.
        foreach (Vessel of in new[] { v, within }) of.Power.ChargeMJ = of.Power.CapacityMJ; // STAGING: charged again
        Vessel beside = Keel(_game, site + new Vector3(30f, 0f, 20f), 4, (T1, 2));
        foreach (int x in _drive.Wait(240)) yield return x;
        Check(beside.Power.Bubbles.Count == 0 && v.Power.Bubbles.Count == 0 && Whole(within),
            $"another structure's bubble grows into the bigger one's edge: both burst, both generators fried, and the one wholly inside the bigger one stands (it {Said(beside)}, the bigger {Said(v)}, the one inside {Said(within)})");
        _game.Zone.Remove(beside);
        _game.Zone.Remove(within);
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;

        // A rocket that bursts the bubble it goes off on harms nothing inside it: no block, and not the sleeper standing in it.
        v = Keel(_game, site, 24, (T1, 4));
        foreach (int x in _drive.Wait((int)(60 * data.Power.ShieldGrowSeconds) + 10)) yield return x;
        fore = v.Power.Bubbles[0];
        Ovaloid stood = Shields.At(v, fore);
        N.Vector3 deck = v.Body.InParentPoint(StructureBridge.CellCenter(v.Structure, new Int3(0, 0, 13)) + N.Vector3.UnitY * 0.5f);
        N.Vector3 was = _game.Survivor.WorldFeet.ToNumerics();
        _game.Survivor.PlaceOutside(deck);
        double max = _game.Suit.Sim.Data.Vitals.Health.Max;
        _game.Suit.Vitals.Health = max;
        foreach (int x in _drive.Wait(10)) yield return x;
        var inside = v.Structure.Blocks().Where(b => b.pos != fore.Cell && stood.Holds(v.Body.InParentPoint(StructureBridge.CellCenter(v.Structure, b.pos)))).ToDictionary(b => b.pos, b => b.block.Hp);
        var outside = v.Structure.Blocks().Where(b => b.pos != fore.Cell && !inside.ContainsKey(b.pos)).ToDictionary(b => b.pos, b => b.block.Hp);
        WeaponDef rocket = _game.Arms.Table.All.Where(d => d.Blast != null && d.Placed == null && d.Bounce == null && d.Homing == null && d.Stick == null && d.Swarm == null && d.Delivery == Delivery.Bolt).OrderByDescending(d => d.Blast.Radius).First(); // (flies straight, goes off where it lands)
        fore.Hp = rocket.Blast.Damage * rocket.Blast.Blocks * 0.3; // STAGING: holding less than what is coming
        N.Vector3 aim = v.Body.InParentPoint(StructureBridge.CellCenter(v.Structure, new Int3(0, 1, 14))), from = aim + N.Vector3.Normalize(N.Vector3.Transform(N.Vector3.UnitZ, v.Body.InParentRotation)) * 30f;
        int slot = _game.Arms.Pool.Spawn(rocket, 0, from, N.Vector3.Normalize(aim - from) * MathF.Max(60f, rocket.Speed), rocket.Damage);
        for (int t = 0; t < 120 && _game.Arms.Pool.Shots[slot].Live; t++) yield return 0;
        foreach (int x in _drive.Wait(3)) yield return x;
        int harmed = inside.Count(kv => !v.Structure.Has(kv.Key) || v.Structure.Get(kv.Key).Hp < kv.Value), hit = outside.Count(kv => !v.Structure.Has(kv.Key) || v.Structure.Get(kv.Key).Hp < kv.Value);
        double hurt = max - _game.Suit.Vitals.Health;
        Check(v.Structure.Get(fore.Cell).Broken && harmed == 0 && hurt <= 0 && hit > 0,
            $"a rocket bursting on a bubble that breaks under it harms nothing inside it: {harmed} of its {inside.Count} blocks inside harmed (its generator aside), the sleeper inside {hurt:F0} hurt; {hit} block(s) outside hit, its generator {(v.Structure.Get(fore.Cell).Broken ? "fried" : "whole")}");
        _game.Survivor.PlaceOutside(was); // (stood back on the ground before the keel under them goes, and whole again)
        _game.Suit.Vitals.Health = max;
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
        foreach (int x in ManyBursts(site, T1)) yield return x;
    }

    ShieldShards Shards => _game.Zone.Shields.Shards;

    /// <summary>
    /// Ten bubbles frying in the same second, one every four frames, four times over: the shards show the latest <see cref="ShieldShards.Most"/>
    /// bursts, from one mesh, and are gone, the mesh freed, soon after each; the shards' own update is timed over every frame they fly
    /// (PLANNING's proof, 21 Dec: at most 0.5 ms at the 99th percentile with ten frying in the same second).
    /// </summary>
    IEnumerable<int> ManyBursts(Vector3 site, string T1)
    {
        const int Count = 10, Rounds = 4, Apart = 4; // (nine alive at once at 0.6 s each, one past the eight shown, so the oldest makes way)
        var keels = new List<Vessel>();
        for (int i = 0; i < Count; i++) keels.Add(Keel(_game, site + new Vector3((i % 4 - 1.5f) * 34f, 0f, 50f + i / 4 * 34f), 8, (T1, 4)));
        var own = new List<double>();
        var whole = new List<double>();
        int mostBursts = 0, mostFlying = 0, made = Shards.MeshesMade, rounds = 0;
        bool ended = true;
        for (int round = 0; round < Rounds; round++)
        {
            foreach (Vessel k in keels)
            {
                foreach (var (id, n) in k.Hits.RepairBill(new Int3(0, 1, 4))) k.Storage.Add(id, n);
                k.Hits.Repair(new Int3(0, 1, 4));
                k.Power.ChargeMJ = k.Power.CapacityMJ; // STAGING: charged again
            }
            foreach (int x in _drive.Wait(60 * 4)) yield return x;
            if (!keels.All(k => k.Power.Bubbles.Count == 1 && k.Power.Bubbles[0].Up)) continue;
            rounds++;
            int t = 0;
            for (; t < 180 && (Shards.Flying > 0 || t <= Apart * (Count - 1)); t++)
            {
                if (t % Apart == 0 && t / Apart < Count)
                {
                    Vessel k = keels[t / Apart];
                    k.Hits.Absorb(k.Power.Bubbles[0], (float)k.Power.Bubbles[0].Block.Hp + 10f, k.ToWorld(k.Power.Bubbles[0].Centre).ToNumerics() + N.Vector3.UnitY * 12f);
                }
                yield return 0;
                if (Shards.Flying == 0) continue;
                own.Add(Shards.LastUpdateMs);
                whole.Add(Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0);
                mostBursts = Math.Max(mostBursts, Shards.Bursts);
                mostFlying = Math.Max(mostFlying, Shards.Flying);
            }
            ended &= Shards.Flying == 0 && !Shards.Drawn && t <= Apart * (Count - 1) + 60 * ShieldShards.Life + 20;
        }
        foreach (Vessel k in keels) _game.Zone.Remove(k);
        double P99(List<double> of) => of.Count == 0 ? double.NaN : of.OrderBy(x => x).ElementAt(Math.Min(of.Count - 1, (int)(of.Count * 0.99)));
        Check(rounds == Rounds && mostBursts == ShieldShards.Most && mostFlying == ShieldShards.Most * ShieldShards.PerBurst && ended && Shards.MeshesMade - made == rounds,
            $"ten bubbles frying in the same second, four times over ({rounds} done): the latest {mostBursts} shown as shards, {mostFlying} at most in the air, from one mesh a time ({Shards.MeshesMade - made} made in {rounds}), each time all gone and the mesh freed soon after ({(ended ? "so" : "NOT SO")})");
        // TIMING (PowerTest.quiet beside the scene): an unlisted miss is rerun alone in a quiet window, and that run is judged (the Director, 21 Dec).
        // The limit, 0.5 ms, is the designer's: PLANNING's proof gave none.
        Check(own.Count >= 100 && P99(own) <= 0.5,
            $"ten bubbles frying in the same second, the shards' own update takes at most 0.5 ms at the 99th percentile: {P99(own):F3} ms over {own.Count} frames; the whole frame's process time {P99(whole):F1} ms there, beside the 16.7 ms frame (not judged)");
    }
}
