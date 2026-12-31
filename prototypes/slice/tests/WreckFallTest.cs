using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A loose wreck falls as hard far off, where the ground has no collision, as beside its sleeper (T4.8): the same craft wrecked at the same
/// height, dropped once in each place, strikes the ground at the same speed, takes the same damage by the one impact rule, and lies on the ground.
/// So does one that comes down tipped, a corner first (--tip=degrees names how far; else the dice, 5 to 45).
/// And a crate knocked loose, a wreck of one block, falls as far as from a shelf or a hand and is none the worse, however it bounces and rolls.
/// A derelict's biggest piece falls far off without holding up the world's tick, and small pieces that come to rest on it sleep; one let go over a cliff's edge strikes as
/// its lowest corner meets the land, and one over a place's roof meets the roof (--part=big, or roof alone; --part=one is all of the above).
/// What a blow breaks off a hull goes a few pieces a tick, seen all the while (--part=apart).
/// A craft lies on something loose that lies on the ground as on the ground itself (--part=borne).
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/WreckFallTest.tscn [-Extra '--part=big','--shots=folder']
/// </summary>
public partial class WreckFallTest : Node
{
    /// <summary>How high over the ground it is wrecked, m.</summary>
    const float High = 50f;

    readonly Stopwatch _clock = Stopwatch.StartNew();
    Game.Game _game;
    Driver _drive;
    Playthrough _play;
    IEnumerator<int> _run;

    SurfaceZone Zone => _game.Zone;

    public override void _Ready()
    {
        Backstop.Limit(20);
        ProcessPhysicsPriority = 100;
        ProcessPriority = 1000;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    /// <summary>One fall: how fast its hit on the ground was judged, what every strike in it did together, what that speed is worth by the one rule, how it lay after, and how far what it is measured by is off what it collides with.</summary>
    record Fall(float Mass, float Speed, float Damage, float Harm, float Worth, int Strikes, int Blocks, int Left, float Deepest, float Sunk, float Clear, float Still, float Off, Vessel Wreck, float Met);

    static bool Part(string name) => Asked("part") is not { } only || only.Split('+').Contains(name);

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        _play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Zone.Weather.Bridge.Calm = true;
        Zone.Wildlife.Frozen = true;
        Harness.Spare(_game, "the subject is the wreck, not the body");
        if (Part("one")) foreach (int x in One()) yield return x;
        if (Part("big")) foreach (int x in Big()) yield return x;
        if (Part("apart")) foreach (int x in Apart()) yield return x;
        if (Part("wood")) foreach (int x in InAWood()) yield return x;
        if (Part("wood") || Asked("part")?.Split('+').Contains("across") == true) foreach (int x in AcrossTheEdge()) yield return x;
        if (Part("held")) foreach (int x in Held()) yield return x;
        if (Part("held") || Asked("part")?.Split('+').Contains("end") == true) foreach (int x in DugAtOneEnd()) yield return x;
        if (Part("borne")) foreach (int x in Borne()) yield return x;
        if (Part("walk")) foreach (int x in Walk()) yield return x;
        if (Asked("part")?.Split('+').Contains("roof") == true) foreach (int x in OnARoof()) yield return x;
        if (Asked("part")?.Split('+').Contains("trunk") == true) foreach (int x in RoundATrunk()) yield return x; // (red till T4.8)
        foreach (string what in _notHere) GD.Print($"NOT LOOKED AT ON THIS WORLD: {what}");
    }

    /// <summary>A Skiff's wreck far off and beside its sleeper, level and tipped, one on another, and wrecks of one block.</summary>
    IEnumerable<int> One()
    {
        Vector3 far = _play.FlatSpot(_game.Start, 150f, 1.1f, span: 14f, dry: 30f);
        Fall away = null, beside = null;
        foreach (int x in Drop(far, 600f, f => away = f)) yield return x;
        Lies("far off", away);
        Vector3 near = Clear(far, MathF.PI, far);
        foreach (int x in Drop(near, 22f, f => beside = f)) yield return x;
        Lies("beside them", beside);
        Random rng = Rolls.Of("how a falling wreck is tipped");
        float tip = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--tip=")) is { } asked ? float.Parse(asked[6..], System.Globalization.CultureInfo.InvariantCulture) : 5f + 40f * rng.NextSingle();
        float way = rng.NextSingle() * MathF.Tau;
        Vector3 aslant = Clear(far, -MathF.PI / 2f, far, near);
        Fall tipped = null;
        foreach (int x in Drop(aslant, 22f, f => tipped = f, MathX.AxisAngle(new N.Vector3(MathF.Cos(way), 0f, MathF.Sin(way)), Units.Radians(tip)))) yield return x;
        Lies("tipped", tipped);
        Check(beside.Strikes > 0 && away.Strikes > 0 && MathF.Abs(away.Speed - beside.Speed) < 1.5f,
            $"a wreck dropped far off strikes the ground as fast as one beside its sleeper ({away.Speed:F1} m/s, {beside.Speed:F1} beside them; {away.Strikes} and {beside.Strikes} strikes)");
        Check(away.Damage > 0f && MathF.Abs(away.Damage - beside.Damage) < 0.15f * beside.Damage,
            $"and takes the same harm ({away.Damage:F1} damage, {beside.Damage:F1} beside them; one hit at that speed is worth {away.Worth:F1} and {beside.Worth:F1}; {away.Left} of {away.Blocks} blocks left, {beside.Left} of {beside.Blocks})");
        // (A fifth, not a seventh: one that comes down steep rolls off with some of what it fell with, and what it keeps does it no harm.)
        Check(tipped.Damage > 0f && MathF.Abs(away.Damage - tipped.Damage) < 0.2f * away.Damage,
            $"and one that comes down tipped, a corner first, takes the same harm: {tipped.Damage:F1} damage at {tip:F0} degrees in {tipped.Strikes} strikes, judged at {tipped.Speed:F1} m/s, {away.Damage:F1} the level one");
        foreach (int x in LosesALeg(new[] { away, beside, tipped }.Select(f => f.Wreck))) yield return x;
        foreach (int x in Crates(_play.FlatSpot(aslant, 14f, MathF.PI / 2f, 0.1f, span: 12f))) yield return x;
        foreach (int x in Onto(beside.Wreck, away.Damage)) yield return x;
        foreach (int x in Slope(aslant + Vector3.Back * 80f)) yield return x;
        foreach (int x in ClaimedLegOff(Clear(far, MathF.PI * 0.75f, far, near, aslant))) yield return x;
    }

    /// <summary>A leg shot off a wreck where it lies: it got a craft's controls for the ones it had left, which put it to sleep in the middle of a fall and lost it the rest of its strikes.</summary>
    IEnumerable<int> LosesALeg(IEnumerable<Vessel> lying)
    {
        Vessel v = lying.FirstOrDefault(w => Legs(w).Count > 0) ?? throw new InvalidOperationException("SET-UP MISS: none of the wrecks has a leg left");
        int had = Legs(v).Count;
        foreach (int x in ShootALeg(v)) yield return x;
        int left = Legs(v).Count;
        Check(v.IsWreck && v.Controller == null, $"a wreck that loses a leg is a wreck still, with no controls of its own ({left} of {had} legs left{(v.Controller == null ? "" : "; it HAS CONTROLS")})");
    }

    static List<Int3> Legs(Vessel w) => w.Structure.Blocks().Where(b => w.Structure.TypeOf(b.block).Function == "gear").Select(b => b.pos).ToList();

    IEnumerable<int> ShootALeg(Vessel v)
    {
        int had = Legs(v).Count;
        Int3 leg = Legs(v)[0];
        v.Hits.Shot(leg, v.Body.InParentPoint(StructureBridge.CellCenter(v.Structure, leg)), -N.Vector3.UnitY, 1e6f, DamageType.Kinetic);
        foreach (int x in _drive.Wait(3)) yield return x;
        if (Legs(v).Count >= had) throw new InvalidOperationException($"SET-UP MISS: the leg shot at still stands ({Legs(v).Count} of {had})");
    }

    /// <summary>
    /// A Skiff's hull with no core, lying where it came down: a leg shot off it, then claimed with a core and made to fly, it has a craft's controls for the legs it has left, and goes up by them; one
    /// more shot off as it flies leaves it the rest.
    /// </summary>
    IEnumerable<int> ClaimedLegOff(Vector3 at)
    {
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(at.X, at.Z + 14f) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled(30)) yield return x;
        Playthrough.Clearing(Zone, at, 30f);
        Structure plan = TestRows.Ours(Blueprint.Load(File.ReadAllText(GameData.Own("data/blueprints/starter.gbp")), Zone.Data.Catalogue, out _));
        Int3 seat = plan.Core ?? throw new InvalidOperationException("SET-UP MISS: the Skiff's blueprint has no core");
        plan.Clear(seat);
        plan.DirtyChunks.Clear();
        float cell = plan.Grid.CellSize, low = plan.Bounds().min.Y * cell - 0.5f * cell;
        Vessel v = Vessel.SpawnGroundWreck(Zone, plan, (Zone.Grounds.NaturalAt(at.X, at.Z) + Vector3.Up * (0.5f - low)).ToNumerics(), N.Quaternion.Identity);
        for (int t = 0; t < 600 && v.PendingShapes > 0; t++) yield return 0;
        bool wreck = v.IsWreck && v.Controller == null;
        int had = Legs(v).Count;
        foreach (int x in ShootALeg(v)) yield return x;
        bool still = v.IsWreck && v.Controller == null;
        string why = v.ClaimWith(seat);
        v.SwitchMode(CoreMode.Flight);
        int claimed = v.Controller?.Gear?.Count ?? -1;
        v.Storage.Add("biofuel", 40);
        (v.PowerOn, v.Power.ChargeMJ) = (true, v.Power.CapacityMJ);
        if (why != null || !_game.Survivor.Sit(v)) throw new InvalidOperationException($"SET-UP MISS: the wreck isn't claimed, or nobody can sit in it ({why})");
        foreach (int x in _drive.Wait(5)) yield return x;
        float from = v.Body.WorldPosition.Y;
        float Up() => v.Body.WorldPosition.Y - from;
        _game.Controls.Hold(Key.Space);
        for (int t = 0; t < 60 * 20 && Up() < 15f; t++) yield return 0;
        float first = Up();
        foreach (int x in ShootALeg(v)) yield return x;
        int after = v.Controller?.Gear?.Count ?? -1;
        for (int t = 0; t < 60 * 20 && Up() < first + 15f; t++) yield return 0;
        float second = Up();
        _game.Controls.ReleaseAll();
        Check(wreck && still && claimed == had - 1 && first >= 15f && after == had - 2 && second >= first + 15f && !v.IsWreck,
            $"and one claimed with a core after a leg was shot off it flies: a wreck {wreck}, still one with the leg gone {still}; claimed, controls for {claimed} of the {had - 1} legs it had left, {first:F1} m up; another shot off as it flew, for {after}, and {second:F1} m up");
        _game.Survivor.StandUp();
        Zone.Remove(v);
        yield return 0;
    }

    /// <summary>
    /// A flat spot as far from the start as the first one, turned so far round it, where nothing comes down on the wrecks that lie already: the flattest
    /// ground can be the same from several sides of the start, so the next ways round are asked till one gives a spot clear of them.
    /// </summary>
    Vector3 Clear(Vector3 first, float turn, params Vector3[] lying)
    {
        float most = 0f;
        for (int k = 0; k < 12; k++)
        {
            float by = turn + (k + 1) / 2 * (k % 2 == 0 ? 1 : -1) * MathF.Tau / 12f;
            Vector3 at = _play.FlatSpot(_game.Start + (first - _game.Start).Rotated(Vector3.Up, by), 6f, span: 14f, dry: 30f);
            float off = lying.Min(p => at.DistanceTo(p));
            if (off >= 60f) return at;
            most = MathF.Max(most, off);
        }
        throw new InvalidOperationException($"SET-UP MISS: no flat spot round the start is 60 m from the wrecks that lie there ({most:F0} m at best)");
    }

    /// <summary>Judged as soon as it has fallen, the sleeper looking at it.</summary>
    static void Lies(string where, Fall f)
    {
        Check(f.Still < 40f && f.Deepest < 0.5f && MathF.Abs(f.Clear) < 1f,
            $"what is left of the one {where} lies on the ground (still after {f.Still:F0} s, its lowest corner {f.Clear:F2} m over it; {f.Sunk:F2} m into it at the deepest, {f.Deepest:F2} as it struck)");
        Check(f.Off < 0.01f, $"and it is measured by the corners it collides with, its slopes' too, and so is the box the wind meets: {f.Off:F3} m apart at most");
    }

    /// <summary>
    /// One dropped on another that lies there. Where the lower gives way, a ram's harm each; where the ground is right under it, the upper is hurt as by the
    /// ground: never less than the one, nor more than the other. (A ram's by the masses and the speed it met the other at, a quarter off: the lower can lie
    /// tipped or half in its crater, and a blow on its slant is no blow at the full fall.)
    /// </summary>
    IEnumerable<int> Onto(Vessel lying, float level)
    {
        float before = lying.Body.Damage, mass = lying.Body.Mass;
        int had = lying.Structure.Count;
        Fall f = null;
        foreach (int x in Drop(lying.Body.InParentCenterOfMass.ToGodot(), 22f, g => f = g, onto: lying)) yield return x;
        if (f.Met < 12f) throw new InvalidOperationException($"SET-UP MISS: the one dropped on the other met it at {f.Met:F1} m/s: it glanced off, or missed it");
        float under = lying.Body.Damage - before;
        float ram = 0.75f * Impacts.Damage(Impacts.ReducedMass(mass, f.Mass), f.Met, Zone.Physics.Rules.Contacts);
        Check(f.Harm > ram && under > ram && f.Harm < 1.15f * level,
            $"one dropped on another where it lies is hurt, and so is the other: {f.Harm:F1} damage and {f.Blocks - f.Left} blocks, {under:F1} and {had - lying.Structure.Count} the lower ({ram:F1} at least at the {f.Met:F1} m/s it met it at, {level:F1} on level ground)");
    }

    /// <summary>
    /// Crates cut off their posts, turned each its own way and dropped as fast as a fall may be that costs nothing, at the most the rule lets off. On level ground, with its sleeper beside it so it is solid:
    /// one that rolls down a slope from there falls further than that, and may well come to harm (30 Dec: 20 m down a dune's steep face, 8.2 m/s at its foot, over the safe speed).
    /// </summary>
    IEnumerable<int> Crates(Vector3 at)
    {
        const int many = 6;
        const float Lower = 0.5f;
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(at.X, at.Z - 11f) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled(30)) yield return x;
        for (int t = 0; t < 600 && !Zone.Streamer.CollidesAt(at); t++) yield return 0;
        Playthrough.Clearing(Zone, at, 20f);
        var crates = new List<Vessel>();
        for (int k = 0; k < many; k++)
        {
            Vector3 g = Zone.Grounds.NaturalAt(at.X + (k % 3 - 1) * 5f, at.Z + (k / 3 - 0.5f) * 5f);
            var own = new Structure(Zone.Data.Catalogue) { Name = $"Post{k}" };
            for (int x = 0; x < 3; x++) own.Set(new Int3(x, 0, 0), Building.Make(own, Zone.Data.Catalogue.Type(x < 2 ? "iron-plated" : "container-t1")));
            own.DirtyChunks.Clear();
            Vessel post = Vessel.SpawnBase(Zone, own, (g + Vector3.Up * 0.5f).ToNumerics(), 0f);
            var before = Zone.Vessels.ToHashSet();
            for (int x = 1; x >= 0; x--) // the block that holds it first, then the stump
            {
                N.Vector3 local = StructureBridge.CellCenter(own, new Int3(x, 0, 0)) - N.Vector3.UnitZ * own.Grid.CellSize * 0.5f;
                post.Hits.Shot(new Int3(x, 0, 0), post.Body.InParentPoint(local), MathX.Rotate(post.Body.InParentRotation, -N.Vector3.UnitZ), 1e6f, DamageType.Kinetic);
                foreach (int t in _drive.Wait(2)) yield return t;
            }
            crates.AddRange(Zone.Vessels.Where(v => !before.Contains(v) && v.IsWreck && v.Structure.Count == 1));
        }
        if (crates.Count != many) throw new InvalidOperationException($"SET-UP MISS: {crates.Count} of {many} crates came loose of their posts");
        float gravity = Zone.Physics.Zone.Strength, safe = Zone.Physics.Rules.Contacts.SafeSpeed - 0.5f, high = safe * safe / (2f * gravity);
        Random rng = Rolls.From(WorldChoice.Tested.Seed);
        foreach (Vessel v in crates) // STAGING: each at the height whose fall ends just under the safe speed, turned its own way
        {
            (v.Body.InParentVelocity, v.Body.InParentAngularVelocity) = (N.Vector3.Zero, N.Vector3.Zero);
            v.Body.InParentRotation = N.Quaternion.CreateFromYawPitchRoll(rng.NextSingle() * MathF.Tau, rng.NextSingle() * MathF.Tau, rng.NextSingle() * MathF.Tau);
            v.Body.InParentPosition = v.Body.InParentPosition with { Y = v.Body.InParentPosition.Y + v.DepthBelow() + high };
            v.Binding.Teleport();
        }
        float[] whole = crates.Select(v => v.Structure.Blocks().Sum(b => b.block.Hp)).ToArray();
        float fastest = 0f, damage = 0f;
        int strikes = 0;
        var met = new float?[many]; // where each first struck
        void Struck(ImpactInfo i)
        {
            int k = crates.FindIndex(v => v.Body == i.Body);
            if (k < 0) return;
            met[k] ??= i.Point.Y;
            (fastest, strikes) = (MathF.Max(fastest, i.Speed), strikes + 1);
            damage += i.Damage;
        }
        Zone.Physics.Impact += Struck;
        foreach (int t in _drive.Wait(60 * 6)) yield return t;
        for (int t = 0; t < 60 * 20 && crates.Any(v => !v.Body.Asleep); t++) yield return 0;
        Zone.Physics.Impact -= Struck;
        // Its lowest corner at rest, against the ground it first struck.
        float[] lower = crates.Select((v, k) => v.Body.Asleep && met[k] is { } y ? y - v.ShapeCorners().Min(c => c.Y) : float.PositiveInfinity).ToArray();
        if (lower.Any(l => l > Lower)) throw new InvalidOperationException($"SET-UP MISS: the ground at {at} isn't level enough for a fall of {high:F1} m: the crates came to rest {string.Join(", ", lower.Select(l => float.IsInfinity(l) ? "NEVER" : $"{l:F2}"))} m lower than where they first struck, {Lower:F1} at the most");
        GD.Print($"  (six crates at {at}, at rest {string.Join(", ", lower.Select(l => $"{l:F2}"))} m lower than where they first struck)");
        int worse = crates.Where((v, k) => v.Structure.Count != 1 || v.Structure.Blocks().Sum(b => b.block.Hp) < whole[k]).Count();
        Check(strikes >= many && fastest > safe - 2f && damage == 0f && worse == 0,
            $"a crate knocked loose falls {high:F1} m and is none the worse ({many} crates, {strikes} strikes, the fastest {fastest:F1} m/s, {damage:F3} damage; {worse} of them the worse for it)");
    }

    /// <summary>
    /// A sloped block knocked loose out where the ground has no collision, let down on its sloping face: it lies on that face, not on the
    /// corner of a whole cube round it.
    /// </summary>
    IEnumerable<int> Slope(Vector3 from)
    {
        const float Away = 80f; // (ground once solid stays so within three columns of 16 m each way, 64 m at the most: at 60 m one spot in four was solid still)
        Vector3 at = from;
        for (int k = 0; k < 8 && (k == 0 || Zone.Streamer.CollidesAt(at)); k++)
        {
            // (A wreck of the drops before that lies partly on the solid ground keeps what is under the rest of it, up to a column or two past itself: on past it.)
            if (k > 0) GD.Print($"  (the ground at {at:F0} stays solid with the sleeper {Away:F0} m off: the nearest wreck lies {Zone.Vessels.Where(w => w.IsWreck).Min(w => (GodotMath.WorldTransformOf(w.Body).Origin - at).Length()):F0} m from it)");
            at = _play.FlatSpot(from + Vector3.Back * 40f * k, 6f, span: 6f, dry: 10f);
            Vector3 stand = at + Vector3.Back * Away;
            _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(stand.X, stand.Z) + Vector3.Up * 0.3f).ToNumerics());
            foreach (int x in _drive.UntilSettled(30)) yield return x;
            for (int t = 0; t < 60 * 5 && Zone.Streamer.CollidesAt(at); t++) yield return 0;
        }
        if (Zone.Streamer.CollidesAt(at)) throw new InvalidOperationException($"SET-UP MISS: the ground collides at {at} with the sleeper {Away:F0} m off");
        if (Zone.Weather.Sim is { IsStill: false } sky) sky.Snap(Weather.Model.WeatherKind.Clear); // no wind to turn it
        Vector3 up = Zone.Grounds.NaturalAt(at.X, at.Z) + Vector3.Up * 6f;
        Playthrough.Clearing(Zone, up, 15f);
        BlockType plate = Zone.Data.Catalogue.Type("iron-plated");
        var own = new Structure(Zone.Data.Catalogue) { Name = "Slope" };
        for (int x = 0; x < 3; x++) own.Set(new Int3(x, 0, 0), Building.Make(own, plate, x < 2 ? null : Zone.Data.Catalogue.Shape("slope")));
        own.DirtyChunks.Clear();
        Vessel post = Vessel.SpawnBase(Zone, own, up.ToNumerics(), 0f);
        var before = Zone.Vessels.ToHashSet();
        for (int x = 1; x >= 0; x--) // the block that holds it first, then the stump
        {
            N.Vector3 local = StructureBridge.CellCenter(own, new Int3(x, 0, 0)) - N.Vector3.UnitZ * own.Grid.CellSize * 0.5f;
            post.Hits.Shot(new Int3(x, 0, 0), post.Body.InParentPoint(local), MathX.Rotate(post.Body.InParentRotation, -N.Vector3.UnitZ), 1e6f, DamageType.Kinetic);
            foreach (int t in _drive.Wait(2)) yield return t;
        }
        Vessel v = Zone.Vessels.SingleOrDefault(w => !before.Contains(w) && w.IsWreck && w.Structure.Count == 1) ?? throw new InvalidOperationException("SET-UP MISS: the slope came to no wreck of its own");
        float Clear() => Real(v).Min(p => p.Y - Zone.Grounds.Top(p.X, p.Z));
        // STAGING: turned so that the edge the slope cuts off its cell is the lowest, and let go a metre up, at rest.
        v.Body.InParentRotation = N.Quaternion.Identity;
        v.Binding.Teleport();
        yield return 0;
        List<Vector3> corners = Real(v);
        N.Vector3 cell = v.Body.InParentPoint(StructureBridge.CellCenter(v.Structure, v.Structure.Blocks().Single().pos)), cut = N.Vector3.Normalize(cell - corners.Aggregate(Vector3.Zero, (a, b) => a + b).ToNumerics() / corners.Count);
        N.Vector3 axis = N.Vector3.Cross(cut, -N.Vector3.UnitY);
        v.Body.InParentRotation = MathX.AxisAngle(MathX.SafeNormalize(axis, N.Vector3.UnitX), MathF.Acos(Math.Clamp(-cut.Y, -1f, 1f)));
        (v.Body.InParentVelocity, v.Body.InParentAngularVelocity) = (N.Vector3.Zero, N.Vector3.Zero);
        v.Binding.Teleport();
        yield return 0;
        v.Body.InParentPosition = v.Body.InParentPosition with { Y = v.Body.InParentPosition.Y - Clear() + 1f };
        v.Binding.Teleport();
        for (int t = 0; t < 60 * 10 && !Zone.Held.Contains(v.Body); t++) yield return 0;
        yield return 0;
        float clear = Clear();
        Check(Zone.Held.Contains(v.Body) && MathF.Abs(clear) < 0.05f * v.Structure.Grid.CellSize,
            $"a slope knocked loose far off lies on the ground on its sloping face ({clear:F2} m over it, a block being {v.Structure.Grid.CellSize:F1} m; held there {Zone.Held.Contains(v.Body)})");
    }

    /// <summary>The stock starter ship wrecked in the air over a spot, level (or turned) and still, and left to fall with the sleeper so far from it.</summary>
    IEnumerable<int> Drop(Vector3 at, float off, Action<Fall> fell, N.Quaternion? turned = null, Vessel onto = null)
    {
        Vector3 stand = at + Vector3.Back * off;
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(stand.X, stand.Z) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled(30)) yield return x;
        for (int t = 0; t < 60 * 30 && Zone.Streamer.CollidesAt(at) != off < 100f; t++) yield return 0;
        if (Zone.Streamer.CollidesAt(at) != off < 100f) throw new InvalidOperationException($"SET-UP MISS: collision at {at} with the sleeper {off} m off: {Zone.Streamer.CollidesAt(at)}");
        if (Zone.Weather.Sim is { IsStill: false } sky) sky.Snap(Weather.Model.WeatherKind.Clear); // no lightning
        Vector3 up = Zone.Grounds.NaturalAt(at.X, at.Z) + Vector3.Up * High;
        Playthrough.Clearing(Zone, up, 60f);
        Structure plan = TestRows.Ours(Blueprint.Load(File.ReadAllText(GameData.Own("data/blueprints/starter.gbp")), Zone.Data.Catalogue, out _));
        Vessel v = Vessel.Spawn(Zone, plan, up.ToNumerics(), 0f, false);
        for (int t = 0; t < 600 && v.PendingShapes > 0; t++) yield return 0;
        float Clear() => -v.DepthBelow();
        Zone.Physics.Hurt(v.Body, v.Body.Integrity * 2f + 1e5f);
        for (int t = 0; t < 60 && !v.IsWreck; t++) yield return 0;
        if (!v.IsWreck) throw new InvalidOperationException("SET-UP MISS: the ship took the damage and is no wreck");
        // STAGING: set level (or turned) and still at the one height, whatever it did as it broke.
        (v.Body.InParentRotation, v.Body.InParentVelocity, v.Body.InParentAngularVelocity) = (turned ?? N.Quaternion.Identity, N.Vector3.Zero, N.Vector3.Zero);
        v.Body.InParentPosition = v.Body.InParentPosition with { X = at.X, Z = at.Z };
        v.Body.InParentPosition = v.Body.InParentPosition with { Y = v.Body.InParentPosition.Y - Clear() + High };
        v.Binding.Teleport();
        float speed = 0f, damage = 0f, deepest = 0f, met = 0f, mass = v.Body.Mass, whole = v.Body.Damage;
        int strikes = 0, blocks = v.Structure.Count, tick = 0;
        void Struck(ImpactInfo i)
        {
            if (i.Other != null && (i.Body == v.Body || i.Other == v.Body))
            {
                Body other = i.Body == v.Body ? i.Other : i.Body;
                if (other == onto?.Body) met = MathF.Max(met, i.Speed);
                GD.Print($"  tick {tick}: it met {other.Label} ({other.Kind}, {other.Mass:F0} kg, {other.Motion}) at {i.Speed:F1} m/s, {i.Damage:F1} damage, {Clear():F1} m up");
            }
            if (i.Body != v.Body || i.Other != null) return;
            speed = MathF.Max(speed, i.Speed);
            damage += i.Damage;
            strikes++;
            GD.Print($"  strike {strikes}, tick {tick}: {i.Speed:F1} m/s on {i.Surface}, {i.Damage:F1} damage, normal {i.Normal:F2}, {(i.Point - v.Body.InParentCenterOfMass):F1} from its middle; it goes at {v.Body.InParentVelocity:F1}, turning {v.Body.InParentAngularVelocity:F2}");
        }
        Zone.Physics.Impact += Struck;
        // (14 s at least; then till it has been still for a second, as one can roll on a good way after it has struck, and rocks to a stop: it is slow
        // for a tick at each end of a swing. One that isn't by 40 s fails.)
        int still = 0;
        for (int t = 0; t < 60 * 14 || t < 60 * 40 && still < 60; t++)
        {
            yield return 0;
            tick = t;
            still = v.Body.InParentVelocity.Length() < 0.1f ? still + 1 : 0;
            deepest = MathF.Max(deepest, Sunk(v));
            if (t % 60 == 0) GD.Print($"  {off:F0} m off, {t / 60} s: {Clear():F1} m up, {-v.Body.InParentVelocity.Y:F1} m/s down, {v.Body.InParentVelocity.Length():F1} in all, {v.Structure.Count} blocks, held {Zone.Held.Contains(v.Body)}, asleep {v.Body.Asleep}");
        }
        Zone.Physics.Impact -= Struck;
        foreach (int x in _drive.LookAt(v.Body.InParentCenterOfMass.ToGodot(), 5)) yield return x;
        fell(new Fall(mass, speed, damage, v.Body.Damage - whole, Impacts.Damage(mass, speed, Zone.Physics.Rules.Contacts, v.Body.Kind), strikes, blocks, v.Structure.Count, deepest, Sunk(v), Clear(),
            still >= 60 ? (tick + 1) / 60f : float.PositiveInfinity, Off(v), v, met));
    }

    /// <summary>How far into the ground its deepest corner is, m, by the shortest way out of it (straight up, a corner a hand's breadth into a crater's wall is half a metre deep).</summary>
    float Sunk(Vessel v)
    {
        float most = 0f;
        foreach (Vector3 c in v.ShapeCorners())
        {
            if (!Zone.Grounds.Solid(c)) continue;
            float d = 0.05f;
            while (d < 3f && Ways.All(w => Zone.Grounds.Solid(c + w * d))) d += 0.05f;
            most = MathF.Max(most, d);
        }
        return most;
    }

    static readonly Vector3[] Ways = Enumerable.Range(0, 27).Where(i => i != 13).Select(i => new Vector3(i % 3 - 1, i / 3 % 3 - 1, i / 9 - 1).Normalized()).ToArray();

    /// <summary>How far what a vessel is measured by (<see cref="Vessel.ShapeCorners"/>, and the box the wind meets) is off the shapes the engine has of it, m, at most in any of 26 directions.</summary>
    static float Off(Vessel v)
    {
        List<Vector3> real = Real(v), asked = v.ShapeCorners().ToList();
        float off = 0f;
        for (int i = 0; i < 27; i++)
        {
            var way = new Vector3(i % 3 - 1, i / 3 % 3 - 1, i / 9 - 1).Normalized();
            if (i != 13) off = MathF.Max(off, MathF.Abs(asked.Max(p => p.Dot(way)) - real.Max(p => p.Dot(way))));
        }
        Transform3D own = v.HullShapes.Owner.GlobalTransform.AffineInverse();
        List<Vector3> local = real.Select(p => own * p).ToList();
        Vector3 box = (local.Aggregate((a, b) => a.Max(b)) - local.Aggregate((a, b) => a.Min(b)) - v.Body.DragBox.ToGodot()).Abs();
        return MathF.Max(off, box[(int)box.MaxAxisIndex()]);
    }

    /// <summary>Every corner of the shapes the engine has a vessel collide with, in the world.</summary>
    static List<Vector3> Real(Vessel v)
    {
        return HullSolids.Standing(v.HullShapes).SelectMany(c => (c.Shape switch
        {
            BoxShape3D box => Enumerable.Range(0, 8).Select(i => box.Size * new Vector3((i & 1) - 0.5f, (i >> 1 & 1) - 0.5f, (i >> 2) - 0.5f)),
            ConvexPolygonShape3D hull => hull.Points,
            _ => throw new InvalidOperationException($"a shape this test doesn't know: {c.Shape}"),
        }).Select(p => c.At * p)).ToList();
    }
}
