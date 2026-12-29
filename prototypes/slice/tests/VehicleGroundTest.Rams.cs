using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Construction;
using Slice.Game;
using Slice.Player;
using Slice.Ui;
using Slice.Vessels;
using N = System.Numerics;
using Plant = GalHack.Plants.Plant;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Craft flown into trees (owner, 17 Dec: "A light ship happily steamrolls through trees without a care in the world, no stopping power or
/// damage from collission offered by trees"; 20 Dec: hurt from the same speed as by anything else, toppled or not by their mass and the
/// vehicle's): the smallest flyer and the biggest into this world's own lightest, middling and heaviest trees at three speeds, each held to
/// what the two masses give, and the smallest flown on under power into a wood; on a world without trees, on one of another kind. (--rams-only for these alone; --shots=DIR, in a window: pictures of them.)
/// </summary>
public partial class VehicleGroundTest
{
    static readonly float[] RamSpeeds = { 7.5f, 14f, 24f };

    readonly string _ramShots = OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--shots=")).Select(a => a["--shots=".Length..]).FirstOrDefault();
    int _site = 40;

    void RamShot(string name)
    {
        if (_ramShots == null) return;
        string file = System.IO.Path.Combine(_ramShots, name);
        GD.Print(GetViewport().GetTexture().GetImage().SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
    }

    /// <summary>What a hit did: how fast the craft was going and how squarely it closed (its hardest blow, where it met a stem on a slant first), the speed it took off the craft (over what its assist brakes in a tick), its damage, whether the tree fell, and every blow of it, told.</summary>
    readonly record struct Rammed(float Going, float Closing, float Lost, float Damage, bool Felled, string Blows = "", float[] Struck = null);

    /// <summary>
    /// What a hit owes by the two masses, worked out here again from the data's figures alone (t, m/s): the craft shares its way with the
    /// tree and pays for breaking every kilogram of it, or, without the energy for that, is stopped by it; hurt by the mass that took part
    /// in it, over the one safe speed.
    /// </summary>
    static Rammed Owed(PhysicsRules rules, float craft, float tree, float going, float closing)
    {
        float shared = closing * craft / (craft + tree), left = shared * shared - 2f * rules.Flora.BreakEnergy * tree / craft, over = MathF.Max(0f, closing - rules.Contacts.SafeSpeed);
        bool falls = left >= 0f;
        float lost = falls ? closing - MathF.Min(shared, MathF.Sqrt(left)) : closing;
        return new Rammed(going, closing, lost * closing / going, (falls ? craft * tree / (craft + tree) : craft) * over * over * rules.Contacts.DamageScale, falls);
    }

    /// <summary>What a hit of one tree owes: by its hardest blow, and where the tree stands, the harm of every other blow of it on top, each by its own speed (met on a slant it is met again).</summary>
    static Rammed Owed(PhysicsRules rules, float craft, float tree, Rammed did)
    {
        Rammed owed = Owed(rules, craft, tree, did.Going, did.Closing);
        return owed.Felled || did.Struck == null ? owed : owed with { Damage = did.Struck.Sum(c => Owed(rules, craft, tree, did.Going, c).Damage) };
    }

    IEnumerable<int> TreeRams()
    {
        GD.Print("== craft into trees ==");
        Kinds(); // (finds the biggest flyer)
        string family = OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--tree=")).Select(a => a["--tree=".Length..]).FirstOrDefault(); // (--tree=Broadleaf: that family's alone)
        bool stilts = OS.GetCmdlineUserArgs().Contains("--stilts"); // (a tree on stilts and nothing else: worlds rolled till one grows them)
        bool Wanted(Plant p) => family == null || p.Family.ToString() == family;
        foreach (int x in Wooded(k => (!stilts || k.Species.Genome.Stilts > 0) && Wanted(k.Species))) yield return x;
        List<Grove.Kind> all = Grove.Kinds(_game, Wanted);
        if (all.Count == 0)
        {
            Fail($"SET-UP MISS: no tree grows on the run's world or on one of any other kind ({_game.World} the last): nothing to fly into");
            yield break;
        }
        if (OS.GetCmdlineUserArgs().Contains("--wood-frames"))
        {
            foreach (int x in WoodFrames(all)) yield return x;
            yield break;
        }
        if (stilts)
        {
            foreach (int x in OnStilts(all)) yield return x;
            yield break;
        }
        // (the lightest that stands as high as the belly of a craft on its gear: the biggest goes over a lower one untouched)
        Grove.Kind least = all.FirstOrDefault(k => k.Height >= 4f);
        if (least.Species == null)
        {
            Fail($"SET-UP MISS: no tree 4 m tall grows on {_game.World} to be rammed");
            yield break;
        }
        var trees = new[] { ("lightest", least), ("middling", all[all.Count / 2]), ("heaviest", all[^1]) };
        var table = new List<string>();
        float safe = _game.Zone.Physics.Rules.Contacts.SafeSpeed;
        int hits = 0;
        var wrong = new List<string>(); // (hits that did other than the two masses give)
        foreach (LibraryEntry e in new[] { Kinds()[0], _bigFlyer })
        {
            var by = new Dictionary<string, List<Rammed>>();
            float tonnes = 0f;
            // One hit held to what its two masses give, and told.
            void Judge(Rammed did, string size, Grove.Kind kind, float speed)
            {
                Rammed owed = Owed(_game.Zone.Physics.Rules, tonnes, kind.Tonnes, did);
                hits++;
                // (one that stands may throw the craft back: it takes all its way into it, or more)
                bool slowed = owed.Felled ? MathF.Abs(did.Lost - owed.Lost) <= 0.05f + owed.Lost * 0.05f : did.Lost >= owed.Lost - 0.1f;
                if (did.Felled != owed.Felled || !slowed || MathF.Abs(did.Damage - owed.Damage) > 0.0005f + owed.Damage * 0.05f)
                    wrong.Add($"{e.Name} ({tonnes:F0} t) into a {kind} at {did.Closing:F1} m/s: {(did.Felled ? "toppled" : "stands")}, {did.Lost:F2} m/s and {did.Damage:F4}, owed {(owed.Felled ? "toppled" : "standing")}, {owed.Lost:F2} and {owed.Damage:F4} (its blows: {did.Blows})");
                table.Add($"{e.Name} ({tonnes:F0} t) into the {size}, a {kind}, at {speed:F1} m/s: {(did.Felled ? "it topples" : "it stands")}, met at {did.Closing:F1}, {did.Lost:F2} m/s lost, {did.Damage:F4} damage ({did.Blows})");
            }
            foreach (var (size, kind) in trees)
            {
                by[size] = new List<Rammed>();
                foreach (float speed in RamSpeeds)
                {
                    // (A stem that leans or is met off its middle is met on a slant, so slower: at the speed the trees are compared at, another of
                    // the same is flown at, on other ground, till one is met about as fast as it was flown at. Every hit is judged below.)
                    Rammed? square = null;
                    for (int go = 0; go < (speed == RamSpeeds[1] ? 5 : 1) && !(square?.Closing >= speed * 0.93f); go++)
                    {
                        Rammed? got = null;
                        foreach (int x in RamOne(e, kind, speed, (r, t) => (got, tonnes) = (r, t))) yield return x;
                        if (got == null)
                        {
                            Fail($"SET-UP MISS: the {e.Name} flown into a {kind} at {speed:F1} m/s never met it");
                            yield break;
                        }
                        if (square == null || got.Value.Closing > square.Value.Closing) square = got;
                        Judge(got.Value, size, kind, speed);
                    }
                    by[size].Add(square.Value);
                }
            }
            foreach (string line in table) GD.Print("  " + line);
            table.Clear();
            Check(by.Values.All(r => r.All(x => x.Damage > 0f == x.Closing > safe) && r[0].Damage == 0f && r.All(x => r.All(y => y.Closing <= MathF.Max(safe, x.Closing) || y.Damage > x.Damage))),
                $"the {e.Name} is unhurt by any tree under {safe:F0} m/s, as by anything else, and hurt more the faster over it: {string.Join("; ", by.Select(b => $"the {b.Key} {string.Join(", ", b.Value.Select(r => $"{r.Damage:F4}"))}"))}");
            // Like is held to like: two hits closing within a tenth of each other's speed (a stem met on a slant is met slower, whatever it weighs).
            static bool Like(Rammed a, Rammed b) => MathF.Abs(a.Closing - b.Closing) <= 0.1f * MathF.Max(a.Closing, b.Closing);
            // (one tree always met on more of a slant than the other: the other is flown at again as fast as that one was met, till the two are alike)
            var alike = new Dictionary<(string, string), (Rammed A, Rammed B)>();
            foreach (var (less, more) in new[] { ("lightest", "middling"), ("middling", "heaviest") })
            {
                (Rammed A, Rammed B) two = (by[less][1], by[more][1]);
                for (int go = 0; go < 4 && !Like(two.A, two.B); go++)
                {
                    bool first = two.A.Closing > two.B.Closing;
                    string size = first ? less : more;
                    Grove.Kind kind = trees.First(t => t.Item1 == size).Item2;
                    float speed = RamSpeeds[1] * MathF.Min(two.A.Closing, two.B.Closing) / MathF.Max(two.A.Closing, two.B.Closing);
                    Rammed? got = null;
                    foreach (int x in RamOne(e, kind, speed, (r, t) => (got, tonnes) = (r, t))) yield return x;
                    if (got is not { } again) break;
                    Judge(again, size, kind, speed);
                    GD.Print("  " + table[^1]);
                    table.Clear();
                    if (Like(again, first ? two.B : two.A)) two = first ? (again, two.B) : (two.A, again);
                }
                alike[(less, more)] = two;
            }
            var pairs = new[] { ("lightest", "middling"), ("middling", "heaviest") }.SelectMany(p => Enumerable.Range(0, 3).Select(i => (p.Item1, p.Item2, I: i, A: i == 1 ? alike[p].A : by[p.Item1][i], B: i == 1 ? alike[p].B : by[p.Item2][i]))).ToList();
            string told = string.Join("; ", by.Select(b => $"the {b.Key} {string.Join(", ", b.Value.Select(r => $"{r.Lost:F2} m/s and {r.Damage:F4} met at {r.Closing:F1}"))}"));
            var unlike = pairs.Where(p => p.I == 1 && !Like(p.A, p.B)).ToList();
            if (unlike.Count > 0) Fail($"SET-UP MISS: too few like hits to judge the {e.Name} by at {RamSpeeds[1]:F0} m/s: {string.Join("; ", unlike.Select(p => $"the {p.Item1} met at {p.A.Closing:F1}, the {p.Item2} at {p.B.Closing:F1}"))}");
            // (two that both stand both stop it dead, neither more than the other)
            bool heavier = pairs.Where(p => Like(p.A, p.B)).All(p => !p.A.Felled && !p.B.Felled
                || p.A.Lost < p.B.Lost + 0.01f && (p.I == 0 || p.A.Damage < p.B.Damage + (p.Item1 == "lightest" ? 0.001f : 0f)));
            Check(heavier, $"the {e.Name} is hurt and slowed more by the heavier tree, met as fast ({pairs.Count(p => Like(p.A, p.B))} of {pairs.Count} pairs): {told}");
        }
        Check(hits >= 18 && wrong.Count == 0, $"each of {hits} trees rammed topples or stands, and costs the speed and the hull, that its own mass and the craft's give: {(wrong.Count == 0 ? "all" : string.Join("; ", wrong))}");
        foreach (int x in OnStilts(all)) yield return x;
        foreach (int x in IntoWood(all)) yield return x;
    }

    /// <summary>A world with trees like these: the run's own, or the first of one of each other kind that grows any.</summary>
    IEnumerable<int> Wooded(Func<Grove.Kind, bool> wanted)
    {
        foreach (WorldChoice world in WorldChoice.Tested.EveryKind().Take(WorldChoice.Kinds.Count))
        {
            if (Grove.Kinds(_game).Any(wanted)) yield break;
            GD.Print($"  (set-up: no such tree grows on {_game.World}; a world of another kind, {world})");
            _game.QueueFree();
            foreach (int x in _drive.Wait(5)) yield return x;
            _game = new Game.Game { FreePower = true, Interactive = false, SkipIntro = true, World = world };
            AddChild(_game);
            _drive = new Driver(_game);
            foreach (int x in _drive.UntilPlaying()) yield return x;
            _game.Zone.Wildlife.Frozen = true;
            Harness.Spare(_game, "VehicleGroundTest's subject is the vehicles, never the rider's body");
            _game.Mode = GalHack.Items.GameMode.Creative;
        }
    }

    /// <summary>
    /// Where to stand a craft so that, flown straight ahead at a tree that stands, the flat face of a whole block meets its stem first, the
    /// stem's middle well inside it: how far across from <paramref name="at"/> and how far lower, m. A stem leans and is as tall as it is, and a
    /// nose has slopes, which throw a blow aside. The least shift that does it; whether there is one (none: the least that has any block of it meet the stem at all; not a number where none does).
    /// </summary>
    bool Square(Structure s, Grove.Stood tree, Vector3 at, Vector3 way, Vector3 side, float room, out float across, out float lower)
    {
        // The stem, cut in short lengths: how far ahead, across and up each is of where the craft stands, and how thick.
        var stem = new List<(float Ahead, float Across, float Up, float Radius)>();
        foreach (var (solid, off) in _game.Zone.Streamer.SolidsNear(tree.Root, 2f + tree.Of.Height).Where(n => n.solid.Id == tree.Id))
            for (float along = -solid.Extents.Y; along <= solid.Extents.Y; along += 0.2f)
            {
                Vector3 p = solid.Center + off + solid.Basis.Y * along - at;
                stem.Add((p.Dot(way), p.Dot(side), p.Y, solid.Extents.X));
            }
        float cell = s.Grid.CellSize, half = cell * 0.5f;
        var front = s.Blocks().Where(b => s.IsSolid(b.block)).GroupBy(b => (b.pos.X, b.pos.Y)).Select(g => g.MinBy(b => b.pos.Z))
            .Select(b => (X: b.pos.X * cell, Y: b.pos.Y * cell, Z: b.pos.Z * cell - half, Flat: s.TypeOf(b.block).IsArmor && s.ShapeOf(b.block).IsCube)).ToList();
        (float Across, float Lower)? any = null;
        foreach (float down in new[] { 0f, 0.35f, 0.7f })
        {
            if (down > room) break;
            for (int i = 0; i < 100; i++)
            {
                float shift = (i + 1) / 2 * 0.15f * (i % 2 == 0 ? 1f : -1f);
                (float Gap, bool Square) first = (float.MaxValue, false);
                foreach (var (ahead, aside, up, radius) in stem)
                    foreach (var (x, y, z, flat) in front)
                    {
                        float dx = MathF.Abs(aside - shift - x), dy = MathF.Abs(up + down - y), ox = MathF.Max(0f, dx - half), oy = MathF.Max(0f, dy - half), d = ox * ox + oy * oy;
                        if (d >= radius * radius) continue;
                        float gap = ahead + z - MathF.Sqrt(radius * radius - d);
                        if (gap < first.Gap - 0.001f) first = (gap, flat && dx < half * 0.7f && oy == 0f);
                    }
                if (first.Square) { (across, lower) = (shift, down); return true; }
                if (first.Gap < float.MaxValue) any ??= (shift, down);
            }
        }
        (across, lower) = any ?? (float.NaN, 0f);
        return false;
    }

    /// <summary>How many strips of ground a ram looks at for one where its tree reaches the craft.</summary>
    const int Strips = 5;

    /// <summary>
    /// A craft set down whole, put level in front of a tree stood for it, its nose a few metres off, flying at it at a speed; its pilot's hands off.
    /// Told: what the hit did, and the craft's mass, t. (Nothing when it never met it.)
    /// </summary>
    IEnumerable<int> RamOne(LibraryEntry e, Grove.Kind kind, float speed, Action<Rammed?, float> told)
    {
        Vessel v = null;
        foreach (int x in SetDown(e, r => v = r)) yield return x;
        if (v?.Flight == null || !_game.Survivor.Sit(v)) { told(null, 0f); yield break; }
        float tonnes = v.Body.Mass / 1000f, crown = kind.Species.CrownRadius * kind.Scale;
        var (lo, hi) = v.Structure.Bounds();
        float cell = v.Structure.Grid.CellSize, nose = -(lo.Z - 0.5f) * cell, tail = (hi.Z + 0.5f) * cell, half = MathF.Max(hi.X + 0.5f, 0.5f - lo.X) * cell;
        Vector3 at = default, way = default, side = default, root = default;
        List<Grove.Stood> tree = null;
        N.Quaternion facing = default;
        bool stands = false;
        // (over ground that rises under it, a long craft is too high for a low tree to reach any of it, and passes over: then other ground)
        for (int go = 0; go < Strips; go++)
        {
            (var from, way) = Grove.Strip(_game, nose + tail + 12f + crown, half + 2f, _site++);
            (side, root) = (way.Cross(Vector3.Up), from + way * (tail + nose + 6f + crown));
            tree = Grove.Plant(_game, new[] { (root, kind) });
            // Its belly a metre over the highest ground under it.
            float ground = float.MinValue;
            for (float d = 0f; d <= nose + tail + 6f; d += 4f)
                foreach (float s in new[] { -half, 0f, half }) { Vector3 p = from + way * d + side * s; ground = MathF.Max(ground, _game.Zone.Grounds.Natural(p.X, p.Z)); }
            at = from + way * tail - side * ((lo.X + hi.X) * 0.5f * cell);
            at.Y = ground + v.Body.Shape.FeetBelowOrigin + 1f;
            facing = MathX.Yaw(MathF.Atan2(-way.X, -way.Z));
            foreach (int x in Grove.Wait(_game, tree, nose + tail + half + 30f, () => Put(v, at.ToNumerics(), facing, N.Vector3.Zero), r => stands = r)) yield return x;
            if (!stands) break;
            bool flat = Square(v.Structure, tree[0], at, way, side, 0.75f, out float across, out float lower), meets = !float.IsNaN(across);
            if (!flat) GD.Print($"  (no flat of the {e.Name}'s nose meets a {kind} first: {(meets ? $"flown {across:F2} m aside and {lower:F2} m lower, where a slope of it does" : $"nothing of it does, {at.Y - v.Body.Shape.FeetBelowOrigin - tree[0].Root.Y:F1} m over its root: {(go < Strips - 1 ? "other ground" : "flown straight at it")}")})");
            if (!meets) continue;
            at += side * across + Vector3.Down * lower;
            break;
        }
        // (put in the air, off its landing: knocked where it stands, it is its legs that hold it, for as long as they reach the ground, not its assists)
        v.Controller.Place(v.Body, at.ToNumerics(), MathF.Atan2(-way.X, -way.Z));
        Put(v, at.ToNumerics(), facing, N.Vector3.Zero);
        Rammed? got = null;
        N.Vector3 ahead = way.ToNumerics();
        ImpactInfo hit = null;
        var blows = new List<string>();
        var struck = new List<float>();
        void Met(ImpactInfo i)
        {
            if (i.Body != v.Body) return;
            blows.Add($"{i.Surface} at {i.Speed:F1} m/s, {i.Damage:F4}, out of it {i.Normal.X:F2} {i.Normal.Y:F2} {i.Normal.Z:F2} on tick {Engine.GetPhysicsFrames() % 1000}");
            if (i.Surface != GalHack.Physics.Surface.Flora) return;
            hit ??= i;
            struck.Add(i.Speed);
        }
        _game.Zone.Physics.Impact += Met;
        float damage = v.Body.Damage;
        // (the pilot gives it just the push its assists take off it, so it meets the tree at the speed it is tried at)
        v.Body.InParentVelocity = ahead * speed;
        float braked = float.MaxValue; // (the least a tick takes off it: what the assists do, not what else it brushes by)
        // (as far as its stem, under a tall one's crown, and a low one's under the whole of its belly)
        for (int t = 0; t < (6f + crown + nose + tail) / speed * 60f + 60f && stands && got == null; t++)
        {
            yield return 0;
            bool down = _game.Zone.Planet.Felled.Contains(tree[0].Id);
            if (hit != null || down) got = new Rammed(speed - MathF.Min(braked, 1f), hit?.Speed ?? speed, speed - N.Vector3.Dot(v.Body.InParentVelocity, ahead) - MathF.Min(braked, 1f), v.Body.Damage - damage, down);
            else
            {
                if (t > 2) braked = MathF.Min(braked, speed - N.Vector3.Dot(v.Body.InParentVelocity, ahead));
                v.Body.InParentVelocity = ahead * speed;
            }
        }
        // One that stands may be met on a slant first, and stop it over the next ticks.
        for (int n = 2; n <= 16 && got is { Felled: false } g0; n++)
        {
            yield return 0;
            got = g0 with { Lost = MathF.Max(g0.Lost, speed - N.Vector3.Dot(v.Body.InParentVelocity, ahead) - MathF.Min(braked, 1f) * n), Damage = v.Body.Damage - damage, Felled = _game.Zone.Planet.Felled.Contains(tree[0].Id) };
        }
        _game.Zone.Physics.Impact -= Met;
        if (got is { } all) got = all with { Blows = string.Join("; ", blows), Closing = struck.Count > 0 ? struck.Max() : all.Closing, Struck = struck.ToArray() };
        if (_ramShots != null && got is { } g && (!g.Felled || kind.Species.Genome.Stilts > 0))
        {
            foreach (int x in _drive.Wait(40)) yield return x;
            foreach (int x in LookOn(v, root, way, side, kind.Height)) yield return x;
            RamShot($"{e.Name}-{(g.Felled ? "felled" : "stopped")}-{speed:F0}.png".Replace(' ', '-').ToLowerInvariant());
        }
        foreach (int x in Away(v)) yield return x;
        told(got, tonnes);
    }

    /// <summary>A tree that stands on stilts, where this world grows one, felled by the biggest flyer as any other is: nothing of it left standing on its roots, its trunk and crown fallen.</summary>
    IEnumerable<int> OnStilts(List<Grove.Kind> all)
    {
        var stilted = all.Where(k => k.Species.Genome.Stilts > 0).ToList();
        if (stilted.Count == 0)
        {
            GD.Print($"  (no tree stands on stilts on this world ({_game.World}))");
            yield break;
        }
        Grove.Kind kind = stilted[stilted.Count / 2];
        var lying = _game.Zone.Trees.GetChildren().OfType<FallingTree>().ToHashSet(); // (those lie a while, then go)
        Rammed? got = null;
        foreach (int x in RamOne(_bigFlyer, kind, 14f, (r, _) => got = r)) yield return x;
        int fallen = _game.Zone.Trees.GetChildren().OfType<FallingTree>().Count(f => !lying.Contains(f)) + _game.Zone.Toppling;
        Check(got is { Felled: true } && fallen > 0, $"a tree on stilts, a {kind}{(kind.Species.Genome.Perched ? " held off the ground by them" : "")}, is felled by the {_bigFlyer.Name} at 14 m/s as any other: {(got?.Felled == true ? "down" : "standing")}, {fallen} fallen");
    }

    /// <summary>The sleeper out on foot to one side of a craft and a tree, looking on both (pictures).</summary>
    IEnumerable<int> LookOn(Vessel v, Vector3 root, Vector3 way, Vector3 side, float height)
    {
        _game.Survivor.StandUp();
        Vector3 eye = root - way * 6f + side * MathF.Max(18f, height * 1.1f);
        eye.Y = _game.Zone.Grounds.Natural(eye.X, eye.Z) + 0.5f;
        _game.Survivor.PlaceOutside(eye.ToNumerics());
        foreach (int x in _drive.Wait(40)) yield return x;
        foreach (int x in _drive.LookAt(root - way * 4f + Vector3.Up * height * 0.35f, 20)) yield return x;
    }

    IEnumerable<int> Away(Vessel v)
    {
        if (_game.Survivor.Seated != null) _game.Survivor.StandUp();
        foreach (int x in _drive.Wait(5)) yield return x;
        Vector3 near = _game.Start;
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(near.X, near.Z) + Vector3.Up * 0.5f).ToNumerics());
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(10)) yield return x;
    }

    /// <summary>
    /// The smallest flyer flown on under full power through 100 m of wood of this world's own trees, every kind and size alike: the trees it
    /// fells cost it, all together, the speed and the hull that their weight and its own give. How far it gets and through how many goes by
    /// what they weigh, and is told, not judged (PLANNING, 20 Dec): a wood of light trees lets a craft through, by their mass.
    /// </summary>
    IEnumerable<int> IntoWood(List<Grove.Kind> all)
    {
        LibraryEntry e = Kinds()[0];
        Vessel v = null;
        foreach (int x in SetDown(e, r => v = r)) yield return x;
        if (v?.Flight == null || !_game.Survivor.Sit(v))
        {
            Fail($"SET-UP MISS: the {e.Name} could not be set down whole to be flown into a wood");
            yield break;
        }
        const float Within = 100f, Deep = Within + 10f, Apart = 7f, Speed = 20f;
        var (lo, hi) = v.Structure.Bounds();
        float cell = v.Structure.Grid.CellSize, tail = (hi.Z + 0.5f) * cell, nose = (0.5f - lo.Z) * cell;
        var (from, way) = Grove.Strip(_game, Deep + nose + tail + 20f, 16f, _site++);
        Vector3 side = way.Cross(Vector3.Up);
        List<Grove.Stood> wood = Grove.Wood(_game, from, way, tail + nose + 14f, Deep, 14f, Apart, all);
        Vector3 at = from + way * tail;
        at.Y = Enumerable.Range(0, 12).Max(i => { Vector3 p = from + way * i * 3f; return _game.Zone.Grounds.Natural(p.X, p.Z); }) + v.Body.Shape.FeetBelowOrigin + 1.5f;
        bool stands = false;
        foreach (int x in Grove.Wait(_game, wood, 26f, () => Put(v, at.ToNumerics(), MathX.Yaw(MathF.Atan2(-way.X, -way.Z)), N.Vector3.Zero), r => stands = r)) yield return x;
        N.Vector3 ahead = way.ToNumerics(), start = v.Body.InParentPosition;
        float Into() => N.Vector3.Dot(v.Body.InParentPosition - start, ahead) - 14f;
        float Along() => N.Vector3.Dot(v.Body.InParentVelocity, ahead);
        // The same way flown first over the tops of it, with nothing to meet: how fast it goes at each metre of it.
        Vector3 over = at with { Y = Enumerable.Range(0, 15).Max(i => CrownTop(from + way * i * 10f, 20f)) + v.Body.Shape.FeetBelowOrigin + 15f };
        var open = new float[(int)Within + 1];
        Put(v, over.ToNumerics(), MathX.Yaw(MathF.Atan2(-way.X, -way.Z)), ahead * Speed);
        _game.Controls.Hold(Key.W);
        for (int i = 0; i < 60 * 20 && Into() < Within; i++)
        {
            yield return 0;
            for (int m = Math.Clamp((int)Into(), 0, (int)Within); Into() >= 0f && m >= 0 && open[m] == 0f; m--) open[m] = Along();
        }
        _game.Controls.ReleaseAll();
        bool flew = Into() >= Within && Down() == 0;
        foreach (int x in Grove.Wait(_game, wood, 26f, () => Put(v, at.ToNumerics(), MathX.Yaw(MathF.Atan2(-way.X, -way.Z)), N.Vector3.Zero), r => stands = r)) yield return x;
        float damage = v.Body.Damage, whole = v.Body.Integrity;
        int blocks = v.Structure.Count;
        // What its trees owe, one by one, by the test's own sum (<see cref="Owed"/>), beside what the ticks that felled them took.
        var blows = new List<(float Closing, N.Vector3 Point, N.Vector3 Normal)>();
        var others = new List<string>(); // (what it met in the tick that is no tree: the ground under a turned craft, a rock)
        void Met(ImpactInfo i)
        {
            if (i.Body != v.Body) return;
            if (i.Surface == GalHack.Physics.Surface.Flora) blows.Add((i.Speed, i.Point, i.Normal));
            else others.Add($"{i.Surface} at {i.Speed:F1} m/s");
        }
        _game.Zone.Physics.Impact += Met;
        (float Speed, float Harm) took = default, owes = default;
        int counted = 0, mixed = 0;
        float gain = 0f, harmed = damage; // (what a tick with nothing met adds to its way: its engines')
        v.Body.InParentVelocity = ahead * Speed;
        _game.Controls.Hold(Key.W);
        int Down() => wood.Count(w => _game.Zone.Planet.Felled.Contains(w.Id));
        int t = 0;
        var speeds = new List<string>();
        (float In, int Trees, float At)? stopped = null; // (brought to a stand the first time, its engines still flat out)
        (float In, float At, float Open) least = (0f, Speed, Speed); // where it was slowest against the open ground's speed at the same metre
        var fell = new List<string>();
        var ticks = new List<string>(); // (each tick that felled one: what it took, what its trees owe, and what else it met)
        var gone = new HashSet<long>();
        // A tree that stands is met once and pushed against for some ticks after, with no blow told of: what it takes then is no fallen tree's.
        const int Against = 15;
        int met = -Against;
        for (; t < 60 * 20 && v.Controller != null && Into() < Within; t++)
        {
            float along = Along(), tonnes = v.Body.Mass / 1000f;
            N.Vector3 heading = v.Body.InParentVelocity;
            blows.Clear();
            others.Clear();
            yield return 0;
            var falling = wood.Where(w => !gone.Contains(w.Id) && _game.Zone.Planet.Felled.Contains(w.Id)).ToList();
            if (blows.Any(b => !_game.Zone.Planet.Felled.Contains(Of(b.Point).Id))) met = t;
            // (each blow is the tree's whose stem it is nearest; a tick that also met one still standing, or just had, or something that is no tree, is neither's)
            Grove.Stood Of(N.Vector3 p) => wood.MinBy(w => new Vector2(w.Root.X - p.X, w.Root.Z - p.Z).Length() - w.Of.Radius);
            if (stopped == null && blows.Count == 0 && falling.Count == 0 && t - met >= Against) gain = Along() - along;
            else if (stopped == null && falling.Count > 0)
            {
                var each = blows.Select(b => (b.Closing, b.Point, b.Normal, Tree: Of(b.Point))).ToList();
                (float Speed, float Harm) before = owes;
                if (others.Count > 0 || t - met < Against || each.Any(b => falling.All(f => f.Id != b.Tree.Id))) mixed++;
                else
                {
                    foreach (var (closing, point, normal, tree) in each)
                    {
                        // What a blow takes, it takes straight out of the stem (or off the face touched, where that is met faster), so by how much of
                        // that lies along the wood: an earlier tree may have turned the craft off its line.
                        N.Vector3 off = N.Vector3.Normalize(new N.Vector3(point.X - tree.Root.X, 0f, point.Z - tree.Root.Z)), way1 = way.ToNumerics();
                        if (!(N.Vector3.Dot(heading, off) < N.Vector3.Dot(heading, normal))) off = normal;
                        Rammed owed = Owed(_game.Zone.Physics.Rules, tonnes, tree.Of.Tonnes, closing, closing);
                        owes = (owes.Speed + owed.Lost * -N.Vector3.Dot(off, way1), owes.Harm + owed.Damage);
                    }
                    took = (took.Speed + along + gain - Along(), took.Harm + v.Body.Damage - harmed);
                    counted += falling.Count;
                }
                ticks.Add($"{t / 60f:F2} s: {along + gain - Along():F1} m/s and {v.Body.Damage - harmed:F2}, {owes.Speed - before.Speed:F1} and {owes.Harm - before.Harm:F2} owed, blows at {string.Join(", ", blows.Select(b => $"{b.Closing:F1}"))}{(others.Count > 0 ? $", and {string.Join(", ", others.Distinct())}" : "")}");
            }
            harmed = v.Body.Damage;
            if (t % 15 == 14) speeds.Add($"{Along():F0}");
            if (Into() is >= 0f and < Within && open[(int)Into()] is > 0f and var free && Along() / free < least.At / least.Open) least = (Into(), Along(), free);
            foreach (Grove.Stood w in wood.Where(w => _game.Zone.Planet.Felled.Contains(w.Id) && gone.Add(w.Id)))
                fell.Add($"{w.Of.Tonnes:F2} t at {t / 60f:F2} s (now {Along():F0} m/s{(stopped != null ? ", after the stand" : "")})");
            if (stopped != null || Along() >= 1f) continue;
            stopped = (Into(), Down(), t / 60f);
            if (_ramShots == null) continue;
            _game.Controls.ReleaseAll();
            foreach (int x in _drive.Wait(20)) yield return x;
            foreach (int x in LookOn(v, v.Body.InParentPosition.ToGodot() + way * nose, way, side, all[all.Count / 2].Height)) yield return x;
            RamShot("light-craft-in-wood.png");
            _game.Survivor.Sit(v);
            _game.Controls.Hold(Key.W);
        }
        _game.Controls.ReleaseAll();
        _game.Zone.Physics.Impact -= Met;
        float into = Into();
        int down = Down();
        bool wrecked = v.Controller == null || v.Structure.Count < blocks * 0.5f;
        GD.Print($"  ({e.Name}, {v.Body.Mass / 1000f:F0} t, full ahead at {Speed:F0} m/s into a wood of {wood.Count} trees, {all[0]} to {all[^1]}: {into:F0} m in after {t / 60f:F1} s, {down} trees down, {v.Body.Damage - damage:F2} of its {whole:F0} hull points, {blocks - v.Structure.Count} blocks gone; m/s every quarter of a second: {string.Join(" ", speeds.Take(40))}; its engines give it {v.Stats?.Accel(ShipHandling.Handling.Direction.Forward):F0} m/s² ahead)");
        GD.Print($"  (trees down, in turn: {string.Join("; ", fell)})");
        GD.Print($"  (the ticks that felled them: {string.Join("; ", ticks)})");
        GD.Print($"  (over the same {Within:F0} m with nothing in its way it goes {string.Join(", ", new[] { 25, 50, 75, (int)Within }.Select(m => $"{open[m]:F0} m/s at {m} m"))}; {into:F0} m into the wood it goes {Along():F0} m/s)");
        string done = wrecked ? "broken in it" : stopped is { } at0 ? $"brought to a stand {at0.In:F0} m in after {at0.At:F1} s, {at0.Trees} trees down" : $"through, slowest at {least.At:F0} m/s {least.In:F0} m in, {least.Open:F0} in the open";
        // (Within an eighth of the sum, set before it was ever run: its engines push and its assists brake while a tree is met, and it turns.)
        bool summed = counted > 0 && MathF.Abs(took.Speed - owes.Speed) <= 0.3f + owes.Speed * 0.125f && MathF.Abs(took.Harm - owes.Harm) <= 0.01f + owes.Harm * 0.125f;
        if (counted == 0) Fail($"SET-UP MISS: the {e.Name} felled no tree in {Within:F0} m of wood to judge it by ({done}; {mixed} ticks it met others too)");
        Check(stands && flew && summed && v.Body.Damage > damage, $"the {e.Name} flown into {Within:F0} m of wood under full power pays for the trees it fells what their weight and its own give: {took.Speed:F1} m/s and {took.Harm:F2} hull points for {counted} trees, {owes.Speed:F1} and {owes.Harm:F2} owed ({done}; {v.Body.Damage - damage:F2} of its {whole:F0} hull points in all, {into:F0} m in and {down} trees down after {t / 60f:F0} s, {mixed} ticks it met others too, all standing {stands}, the open way clear {flew})");
        foreach (int x in Away(v)) yield return x;
    }

    /// <summary>
    /// The frames of the biggest flyer held at 30 m/s, 4 m over the ground, for 300 m through a wood of this world's own trees, a tree every
    /// 7 m (--rams-only --wood-frames, in a quiet window, --minspec=1 for the minimum spec's stand-in): told, to be compared with another build's.
    /// </summary>
    IEnumerable<int> WoodFrames(List<Grove.Kind> all)
    {
        const float Long = 300f, Apart = 7f, Speed = 30f;
        Vessel v = null;
        foreach (int x in SetDown(_bigFlyer, r => v = r)) yield return x;
        if (v?.Flight == null || !_game.Survivor.Sit(v))
        {
            Fail($"SET-UP MISS: the {_bigFlyer.Name} could not be set down whole to be flown through a wood");
            yield break;
        }
        var (from, way) = Grove.Strip(_game, Long + 60f, 22f, _site++);
        List<Grove.Stood> wood = Grove.Wood(_game, from, way, 60f, Long, 21f, Apart, all);
        N.Vector3 ahead = way.ToNumerics();
        N.Quaternion facing = MathX.Yaw(MathF.Atan2(-way.X, -way.Z));
        Vector3 At(float d) { Vector3 p = from + way * d; return p with { Y = _game.Zone.Grounds.Natural(p.X, p.Z) + v.Body.Shape.FeetBelowOrigin + 4f }; }
        bool stands = false;
        foreach (int x in Grove.Wait(_game, wood.Take(40).ToList(), 1f, () => Put(v, At(0f).ToNumerics(), facing, N.Vector3.Zero), r => stands = r)) yield return x;
        var frames = new List<double>();
        var steps = new List<double>();
        var lost = new List<(int Trees, int Blocks)>(); // (up to each frame)
        ulong last = Time.GetTicksUsec();
        void Frame()
        {
            ulong now = Time.GetTicksUsec();
            frames.Add((now - last) / 1000.0);
            last = now;
            lost.Add((_game.Zone.Planet.Felled.Count, v.Structure.Count));
        }
        GetTree().ProcessFrame += Frame;
        for (int t = 0; t < 60 * 12; t++)
        {
            float on = t / 60f * Speed;
            if (on > Long + 60f) break;
            Vector3 at = At(on + Speed / 60f);
            N.Vector3 go = (at.ToNumerics() - v.Body.InParentPosition) * 60f;
            v.Body.InParentRotation = facing;
            v.Body.InParentVelocity = ahead * Speed + N.Vector3.UnitY * Math.Clamp(go.Y, -8f, 8f);
            yield return 0;
            steps.Add(_game.Zone.Host.LastStepMs);
        }
        GetTree().ProcessFrame -= Frame;
        static double At_(List<double> l, double q) => l.OrderBy(x => x).ElementAt((int)Math.Min(l.Count - 1, l.Count * q));
        int down = wood.Count(w => _game.Zone.Planet.Felled.Contains(w.Id));
        string Slow(int i) => $"{frames[i]:F0} ms, {lost[i].Trees - lost[Math.Max(0, i - 3)].Trees} trees down and {lost[Math.Max(0, i - 3)].Blocks - lost[i].Blocks} blocks gone in it and the two before";
        GD.Print($"  (slowest frames: {string.Join("; ", Enumerable.Range(0, frames.Count).OrderByDescending(i => frames[i]).Take(4).Select(Slow))})");
        GD.Print($"WOOD FRAMES: {_bigFlyer.Name} ({v.Body.Mass / 1000f:F0} t) at {Speed:F0} m/s through {Long:F0} m of wood ({wood.Count} trees, {down} down; {(stands ? "all in" : "not all in")}), went {N.Vector3.Dot(v.Body.InParentPosition - from.ToNumerics(), ahead):F0} m: "
                 + $"{frames.Count} frames, ms p50 {At_(frames, 0.5):F1}, p95 {At_(frames, 0.95):F1}, p99 {At_(frames, 0.99):F1}, worst {frames.Max():F1}; over 25 ms {frames.Count(f => f > 25)}, over 33 ms {frames.Count(f => f > 33.4)}; "
                 + $"physics step ms p50 {At_(steps, 0.5):F2}, p99 {At_(steps, 0.99):F2}, worst {steps.Max():F2}{(MinSpec.On ? $"; min spec, {MinSpec.Report}" : "")}");
        foreach (int x in Away(v)) yield return x;
    }
}
