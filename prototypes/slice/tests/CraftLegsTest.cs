using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using Slice.Orbit;
using Slice.Vessels;
using Slice.Worlds;
using static GalHack.Testing.Checks;
using N3 = System.Numerics.Vector3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A landed craft's legs look at the ground again (T4.5). One that lands with nobody near finds no solid ground under its feet; walked up to, every leg is out as far as its own ground is
/// (--part=walk): the world's own ship where it chose to land and on the most uneven ground it fits, and a sleeper's craft left there, put away and brought back. One that comes down hard
/// stands back up on its legs once it has settled (--part=drop): five small forms fallen from 3 m and from 9 m, on flat ground and on uneven, one that struck before its legs were out; with
/// somebody and a crate on its deck; not under a rock, nor without power (--part=held). The ground dug from under one, it comes down onto what is left (--part=dug). What it does where nobody is near and no ground is solid, when something there changes (--part=far). Twenty parked cost nothing a tick (--part=parked).
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/CraftLegsTest.tscn [-Extra '--seed=N','--type=K','--part=walk|drop|held|dug|far|parked','--shots=folder'] [-Window]
/// </summary>
public partial class CraftLegsTest : FocusScene
{
    protected override double WatchdogMinutes => 40;

    /// <summary>How far a leg may be out past its ground or short of it, how far a craft left alone may stir, and how much a craft on its legs may keep the longest of them folded, m.</summary>
    const float Off = 0.03f, Stirs = 0.01f, Folds = 0.05f;

    Game.Game _game;
    SurfaceZone Zone => _game.Zone;
    static readonly CraftForm[] Forms = { CraftForm.Box, CraftForm.Spine, CraftForm.Lifter, CraftForm.TwinBoom, CraftForm.Tug };

    protected override IEnumerable<int> Scenario()
    {
        var visited = new Wanted("ship of its own that lands", tries: 8);
        if (!Part("walk")) visited.Have();
        bool first = true;
        foreach (WorldChoice world in World.Rerolls())
        {
            if (!first && !visited.Again) yield break;
            World = world;
            foreach (int x in Begin()) yield return x;
            _game = Play.Game;
            Quiet(_game);
            Harness.Spare(_game, "the subject is the craft and the ground, never the sleeper's body");
            _game.Mode = GameMode.Creative;
            foreach (int x in Harness.Noon(Zone)) yield return x;
            if (first && Part("parked")) foreach (int x in Parked(TestRows.Ours(_game.StarterPlan))) yield return x;
            if (first && Part("drop")) foreach (int x in Dropped()) yield return x;
            if (first && Part("held")) foreach (int x in HeldOrNot()) yield return x;
            if (first && Part("dug")) foreach (int x in DugAway()) yield return x;
            if (first && Part("far")) foreach (int x in WithNobodyNear()) yield return x;
            if (visited.Again) foreach (int x in Visited(visited)) yield return x;
            if (first && Part("walk")) foreach (int x in LeftThere(TestRows.Ours(_game.StarterPlan))) yield return x;
            first = false;
            _game.QueueFree();
            yield return 0;
            yield return 0;
        }
    }

    static bool Part(string name) => Arg("part") is not { } only || only.Split('+').Contains(name);

    // ---- Its feet -------------------------------------------------------------------------------------------

    /// <summary>One foot: how far its leg is out, how long it is, how far under its hip the ground there is now (null: nothing solid), how far its drawn sole is over the ground's face, as it is solid or will be, and how far out its leg is drawn, m.</summary>
    readonly record struct Foot(float Out, float Length, float? Ground, float Sole, float Drawn)
    {
        /// <summary>How far its leg is out past its solid ground, m: over nothing, into the ground; under, short of it. Not past what it can reach.</summary>
        public float Wrong => Ground is { } g ? Out - Math.Clamp(g, 0f, Length) : 0f;
        public float Folded => Length - Out;
        public override string ToString() => $"{Out:F2} of {Length:F2} out{(Ground is { } g ? $", its ground {g:F2} down" : ", nothing solid under it")}, its sole {Sole * 100f:F0} cm over the ground";
    }

    /// <summary>What a craft's foot would stand on along a line, all of it in the world: a base whose floor it stands on holds it, and its rays are asked in that one's space.</summary>
    N3? Footing(Vessel v, N3 from, N3 to) => Zone.Physics.Footing(v.Body, v.Body.IntoParent(from), v.Body.IntoParent(to), out RayHit hit, out _) ? v.Body.OutOfParent(hit.Point) : null;

    List<Foot> Feet(Vessel v)
    {
        var feet = new List<Foot>();
        if (v.Controller?.Gear is not { } gear) return feet;
        Int3[] blocks = v.Structure.Working().Where(d => v.Structure.TypeOf(d.block).Function == "gear").Select(d => d.pos).ToArray();
        for (int i = 0; i < gear.Count; i++)
        {
            GearLeg leg = gear.Leg(i);
            float drawn = v.Structure.LegAt(blocks[i]).Out;
            N3 hip = v.Body.WorldPoint(leg.Hip), sole = v.Body.WorldPoint(leg.Hip - N3.UnitY * drawn);
            N3? on = Footing(v, hip + N3.UnitY * 0.5f, hip - N3.UnitY * 30f);
            // (On steep broken ground its face lies up to 15 cm under the height the plan gives for the point: Grounds.Top.)
            Vector3 near = new(1f, 6f, 1f);
            float face = on?.Y ?? new GroundFaces(Zone, hip.ToGodot() - near, hip.ToGodot() + near).At(hip.X, hip.Z).Where(y => y < hip.Y + 0.5f).DefaultIfEmpty(float.NaN).Max();
            feet.Add(new(gear.Reach(i), leg.Length, hip.Y - on?.Y, sole.Y - face, drawn));
        }
        return feet;
    }

    static string Said(List<Foot> feet) => feet.Count == 0 ? "no legs" : string.Join("; ", feet.Select((f, i) => $"[{i}] {f}"));

    /// <summary>How much its least folded leg is folded, m: nothing where it stands as high as its feet reach.</summary>
    static float Folded(List<Foot> feet) => feet.Count == 0 ? 0f : feet.Min(f => f.Folded);

    /// <summary>How far the lowest of its hull, its legs' own blocks left out, is over the ground, m.</summary>
    float Belly(Vessel v)
    {
        Structure s = v.Structure;
        float half = s.Grid.CellSize * 0.5f;
        return s.Blocks().Where(b => s.TypeOf(b.block).Function != "gear").SelectMany(b => s.CellsOf(b.pos, b.block)).Select(c =>
        {
            N3 p = v.Body.WorldPoint(StructureBridge.CellCenter(s, c) - N3.UnitY * half);
            return Footing(v, p + N3.UnitY * 0.5f, p - N3.UnitY * 60f) is { } on ? p.Y - on.Y : float.PositiveInfinity;
        }).DefaultIfEmpty(float.NaN).Min();
    }

    // ---- Landed with nobody near, and walked up to ------------------------------------------------------------

    /// <summary>The world's own ship where its own search has it land, and brought to the most uneven ground it fits, each time with nobody near; and walked up to.</summary>
    IEnumerable<int> Visited(Wanted visited)
    {
        SkyTraffic sky = Zone.Traffic;
        for (int i = 0; i < 7200 && !sky.Rolled; i++) yield return 0;
        if (sky.Ship is not { } ship) { visited.Lacked($"{World}: no ship"); yield break; }
        for (int i = 0; i < 60 * 60 * 10 && ship.Phase is not (SkyPhase.Landed or SkyPhase.Wrecked); i++) yield return 0;
        if (ship.Phase != SkyPhase.Landed) { visited.Lacked($"{World}: {ship.Phase}"); yield break; }
        if (Zone.Streamer.CollidesAt(ship.Vessel.Body.WorldPosition.ToGodot())) { visited.Lacked($"{World}: it landed by the sleeper"); yield break; }
        visited.Have();
        ship.Stay(3600f);
        foreach (int x in WalkedUpTo(ship.Vessel, "the world's own ship, where it chose to land", "own")) yield return x;
        if (Uneven(ship.Vessel.Structure, ship.Vessel.Body.WorldPosition.ToGodot(), 120f, 700f) is not { } spot) { Fail($"SET-UP MISS: no uneven ground it fits within 700 m of it on {World}"); yield break; }
        Vector3 off = spot.At + Vector3.Right * 600f; // STAGING: well out of the way of it
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(off.X, off.Z) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in Play.Drive.UntilSettled()) yield return x;
        Vector3 here = Zone.Planet.NearestCopy(spot.At, _game.Survivor.WorldFeet);
        ship.Bring(ship.Bound ?? ship.At, new SkyTraffic.LandingSpot(here.ToNumerics(), spot.Heading));
        for (int i = 0; i < 60 * 60 * 10 && ship.Phase is not (SkyPhase.Landed or SkyPhase.Wrecked); i++) yield return 0;
        if (ship.Phase != SkyPhase.Landed) { Fail($"SET-UP MISS: it never landed on the uneven ground ({ship.Phase})"); yield break; }
        ship.Stay(3600f);
        foreach (int x in WalkedUpTo(ship.Vessel, $"the world's own ship on ground its legs differ by {spot.Folds:F2} m on", "uneven")) yield return x;
    }

    /// <summary>A sleeper's craft left landed far from anyone, on the most uneven ground it fits, put away with its world and brought back as its record has it.</summary>
    IEnumerable<int> LeftThere(Structure plan)
    {
        Vector3 from = _game.Survivor.WorldFeet;
        if (Uneven(plan, from, 250f, 1200f) is not { } spot) { Fail($"SET-UP MISS: no uneven ground a {plan.Name} fits on {World}"); yield break; }
        Vessel v = Vessel.Spawn(Zone, plan, spot.At.ToNumerics(), spot.Heading, landed: true); // STAGING: parked there
        foreach (int x in Play.Drive.Wait(60)) yield return x;
        ZoneLedger.Placing kept = WorldManager.PlacingOf(v, Zone);
        Zone.Remove(v);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        v = WorldManager.PutBack(Zone, Seeds.Record(kept.Id), kept, new Bill());
        foreach (int x in Play.Drive.Wait(60)) yield return x;
        foreach (int x in WalkedUpTo(v, $"a sleeper's {plan.Name} left on ground its legs differ by {spot.Folds:F2} m on, saved and loaded", "left")) yield return x;
        Zone.Remove(v);
        yield return 0;
    }

    /// <summary>
    /// The most uneven dry, clear ground a craft fits (every foot reaches its own, its hull out of it) between two distances from a point, by the landing's own rule: where it stands, its heading,
    /// and how much its most folded leg is folded there. <paramref name="squat"/>: where its hull stands off the ground enough to come down on it hard.
    /// </summary>
    (Vector3 At, float Heading, float Folds)? Uneven(Structure s, Vector3 round, float least, float most, bool squat = false)
        => Spot(s, round, least, most, 40f, (folds, room) => squat && room() < Squats ? folds - 10f : folds) is { } spot ? (spot.At, spot.Heading, spot.Folds) : null;

    /// <summary>
    /// The clear, solid ground by the sleeper where a craft's hull stands the highest off it on its legs, so the furthest it can squat (<c>Room</c>, m): on ground a little uneven the lowest of it
    /// is near the ground however far its legs are out, and it has nothing to get up from.
    /// </summary>
    (Vector3 At, float Heading, float Folds, float Room)? Roomy(Structure s) =>
        Spot(s, _game.Survivor.WorldFeet, RoughGroundSweep.Reach(s) + 5f, 38f, 12f, (_, room) => room(), tries: 700, solid: true);

    (Vector3 At, float Heading, float Folds, float Room)? Spot(Structure s, Vector3 round, float least, float most, float apart, Func<float, Func<float>, float> score, int tries = 4000, bool solid = false)
    {
        var stands = new Standing(s, new StructureVessel(s, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);
        if (stands.Legs.Count == 0) return null;
        float reach = RoughGroundSweep.Reach(s);
        var land = new LandingGround(Zone.Planet, Zone.Infra, new(), round.ToNumerics(), most + reach, stands.Pad);
        (Vector3 At, float Heading, float Folds, float Room)? best = null;
        float top = float.NegativeInfinity;
        for (int i = 0; i < tries; i++)
        {
            float a = Rolled.NextSingle() * MathF.Tau, d = Mathf.Lerp(least, most, Rolled.NextSingle()), heading = Rolled.NextSingle() * MathF.Tau;
            Vector3 at = round + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * d;
            var turn = new Basis(Vector3.Up, heading);
            if (stands.On(land.FloorAt(at.ToNumerics(), reach), turn, at.X, at.Z) is not (var y, 0f)) continue;
            float folds = stands.Legs.Max(l => { Vector3 hip = turn * l.Hip.ToGodot(); return l.Length - (y + hip.Y - Zone.Grounds.Natural(at.X + hip.X, at.Z + hip.Z)); });
            float Room() => stands.Underside.Min(p => { Vector3 low = turn * p; return y + low.Y - Zone.Grounds.Natural(at.X + low.X, at.Z + low.Z); });
            float good = score(folds, Room);
            if (good <= top || solid && !Zone.Streamer.CollidesAt(at with { Y = y }) || land.Taken(at.ToNumerics(), reach) || land.DeckAt(at.ToNumerics()) != null || Zone.Vessels.Any(o => o.Body.WorldPosition.ToGodot().DistanceTo(at) < reach + apart)) continue;
            Vector3 stood = at with { Y = y };
            Zone.Uproot(Zone.InTheWay(s, new Transform3D(turn, stood), 0f, stands.Legs.ToArray()).Select(p => (p.Plant, p.Root)));
            best = (stood, heading, folds, Room());
            top = good;
        }
        return best;
    }

    /// <summary>A craft at rest where the ground isn't solid, its feet measured; then somebody comes to where it still isn't and walks up to it, and they are measured again.</summary>
    IEnumerable<int> WalkedUpTo(Vessel v, string what, string shot)
    {
        Vector3 At() => v.Body.WorldPosition.ToGodot();
        float reach = RoughGroundSweep.Reach(v.Structure);
        bool solid = Zone.Streamer.CollidesAt(At());
        List<Foot> before = Feet(v);
        N3 stood = Place(v);
        GD.Print($"  ({what}, {(solid ? "somebody near" : "nobody near")}, {(_game.Survivor.WorldFeet - At()).Length():F0} m from the sleeper: {Said(before)})");
        foreach (int x in Snap(v, $"{shot}-before", near: false)) yield return x;
        // Off where the ground under it still isn't solid, on the side the ground is most level with it, then on foot.
        Vector3 way = Enumerable.Range(0, 12).Select(k => new Vector3(MathF.Cos(k * MathF.Tau / 12f), 0f, MathF.Sin(k * MathF.Tau / 12f)))
            .MinBy(w => Enumerable.Range(1, 14).Max(m => { Vector3 p = At() + w * (m * 5f), q = At() + w * (m * 5f - 5f); return Wet(p) ? 99f : MathF.Abs(Zone.Grounds.Natural(p.X, p.Z) - Zone.Grounds.Natural(q.X, q.Z)); }));
        Vector3 from = At() + way * 70f;
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(from.X, from.Z) + Vector3.Up * 0.2f).ToNumerics());
        float most = 0f;
        bool woke = false;
        void Watch()
        {
            most = MathF.Max(most, (Place(v) - stood).Length());
            woke |= v.Controller is not { Frozen: true };
        }
        for (int i = 0; i < 1200 && (_game.Survivor.HeldAt != null || i < 60); i++) { Watch(); yield return 0; }
        bool still = !Zone.Streamer.CollidesAt(At());
        foreach (int x in Play.Drive.WalkTo(At() + way * (reach + 3f), 1.5f, 60f, dig: false)) { Watch(); yield return x; }
        if (!Zone.Streamer.CollidesAt(At())) // (something in the way of the walk: put there)
        {
            Vector3 by = At() + way * (reach + 3f);
            _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(by.X, by.Z) + Vector3.Up * 0.2f).ToNumerics());
            GD.Print("  (the walk was stopped: the sleeper put beside it)");
        }
        for (int i = 0; i < 1200 && (i < 180 || !Zone.Streamer.CollidesAt(At())); i++) { Watch(); yield return 0; }
        List<Foot> after = Feet(v);
        GD.Print($"  ({what}, walked up to, {(_game.Survivor.WorldFeet - At()).Length():F0} m off{(still ? "" : ", solid before the walk")}: {Said(after)}; it moved {most * 100f:F1} cm at the most and {(woke ? "woke" : "never woke")})");
        foreach (int x in Snap(v, $"{shot}-after", near: true)) yield return x;
        float wrong = after.Select(f => MathF.Abs(f.Wrong)).DefaultIfEmpty(float.NaN).Max();
        Check(!solid && after.Count > 0 && after.All(f => f.Ground != null) && wrong < Off,
            $"a craft that came to rest with nobody near has every foot on its own ground once somebody walks up: {what}{(solid ? " (SET-UP MISS: solid as it landed)" : "")}, its legs out by up to {wrong * 100f:F0} cm too much or too little; before: {Said(before)}; after: {Said(after)}");
        Check(after.All(f => MathF.Abs(f.Drawn - f.Out) < 0.005f), $"and every leg is drawn as far out as it is: {what}, {Drawn(after)}");
        Check(most < Stirs + 0.02f && !woke, $"and it stands where it stood: {what}, moved {most * 100f:F1} cm at the most, {(woke ? "woke" : "never woke")}");
    }

    bool Wet(Vector3 p) => Zone.Water != null && Zone.Water.LiquidAt(p.X, p.Z, out _);

    /// <summary>Where a craft is on the map, whichever way round it the frame has gone.</summary>
    N3 Place(Vessel v) => Zone.Planet.NearestCopy(v.Body.WorldPosition.ToGodot(), Vector3.Zero).ToNumerics();

    // ---- Down hard ----------------------------------------------------------------------------------------------

    /// <summary>What a craft that came down is like at rest: how far it rose over the lowest it was, and the furthest it strayed level from where it touched down.</summary>
    sealed record Down(string What, bool Landed, List<Foot> Feet, float Belly, float Rose, float Room);

    /// <summary>A craft whose hull stands at least this far off the ground on its legs shows a squat, m.</summary>
    const float Squats = 0.15f;

    /// <summary>Five small forms, each fallen from 3 m and from 9 m, on flat ground, and one of them on uneven ground; and one that struck with its legs not yet all the way out.</summary>
    IEnumerable<int> Dropped()
    {
        var dice = Rolls.Of(nameof(Dropped));
        Vector3 flat = Play.FlatSpot(_game.Start, 55f, 0f, 0.2f, span: 14f);
        foreach (int x in StandAt(_game, flat)) yield return x;
        Playthrough.Clearing(Zone, flat, 45f);
        var down = new List<Down>();
        foreach (float high in new[] { 3f, 9f })
            foreach (CraftForm form in Forms)
                if (Small(form, dice) is { } s && Roomy(s) is { } at)
                    foreach (int x in Drop(s, form, high, at.At, at.Heading, at.Room, $"drop-{form}-{high:F0}", d => down.Add(d))) yield return x;
        CraftForm one = Forms[dice.Next(Forms.Length)];
        if (Small(one, dice) is not { } craft || Roomy(craft) is not { } by || Uneven(craft, flat, 60f, 700f, squat: true) is not { } rough) { Fail($"SET-UP MISS: no uneven ground a {one} fits on {World}"); yield break; }
        foreach (int x in Drop(Copy(craft), one, 3f, by.At, by.Heading, by.Room, $"late-{one}", d => down.Add(d), ", its legs not yet out", late: true)) yield return x;
        foreach (int x in StandAt(_game, rough.At + new Vector3(12f, 0f, 12f))) yield return x;
        foreach (float high in new[] { 3f, 9f })
            foreach (int x in Drop(Copy(craft), one, high, rough.At, rough.Heading, 0f, $"rough-{one}-{high:F0}", d => down.Add(d), $", on ground its legs differ by {rough.Folds:F2} m on")) yield return x;
        var squat = down.Where(d => !d.Landed || Folded(d.Feet) > Folds).ToList();
        int roomy = down.Count(d => d.Room >= Squats);
        Check(down.Count >= 13 && roomy >= 5 && squat.Count == 0,
            $"a craft that came down hard stands on its legs once it is at rest ({down.Count} drops, {roomy} of them with room to squat by {Squats * 100f:F0} cm or more{(roomy < 5 ? ", a SET-UP MISS" : "")}, risen by {down.Min(d => d.Rose):F2} to {down.Max(d => d.Rose):F2} m{string.Concat(squat.Select(d => $"; {d.What}: {(d.Landed ? "" : "not at rest, ")}its legs still folded by {Folded(d.Feet):F2} m at the least, its hull {d.Belly:F2} m off the ground"))})");
        float wrong = down.SelectMany(d => d.Feet).Where(f => f.Ground < f.Length).Select(f => MathF.Abs(f.Wrong)).DefaultIfEmpty(float.NaN).Max();
        Check(wrong < Off, $"and every foot of it that reaches its ground is on it ({down.Count} drops, a leg out by up to {wrong * 100f:F1} cm too much or too little)");
        Check(down.All(d => d.Feet.All(f => MathF.Abs(f.Drawn - f.Out) < 0.005f)), $"and every leg is drawn as far out as it is ({Drawn(down.SelectMany(d => d.Feet))})");
    }

    static string Drawn(IEnumerable<Foot> feet) => $"{feet.Select(f => MathF.Abs(f.Drawn - f.Out)).DefaultIfEmpty(0f).Max() * 1000f:F0} mm out at the most";

    Structure Copy(Structure s) => Blueprint.Load(Blueprint.Save(s), s.Catalogue, out _);

    Structure Small(CraftForm form, Random dice)
    {
        Structure s = null;
        for (int i = 0; i < 12 && s == null; i++) s = SmallCraft.Roll(Zone.Data.Catalogue, CraftRole.Trader, CraftStyle.Freeholder, dice.Next(), Zone.Physics.Zone.Strength, out _, null, form);
        if (s == null) GD.Print($"  (no {form} rolled for this world)");
        return s;
    }

    /// <summary>Its bank full and fuel in its store (STAGING), as the world's own ship is stocked.</summary>
    void Fuel(Vessel v)
    {
        var bill = new Bill();
        if (Zone.Data.Items.TryGet("fuel-pack", out var pack) && pack.FuelUnits > 0) bill.Add(pack.Id, 40);
        v.Storage.AddAll(bill);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
    }

    /// <summary>
    /// STAGING: a flat spot so far out for a craft to stand on, level: of a dozen, the first where its legs take up the ground, else the one that leaves
    /// least under a foot. (A flat spot may step 1.4 m within a craft's reach, a mesa's edge say, and a long craft's feet reach past what is looked at.)
    /// </summary>
    Vector3 FlatFor(Structure plan, float off)
    {
        var stands = new Standing(plan, new StructureVessel(plan, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);
        float span = 1.2f * RoughGroundSweep.Reach(plan);
        (Vector3 At, float Gap)? best = null;
        for (int k = 0; k < 12 && best is not { Gap: < Standing.Any }; k++)
        {
            Vector3 at = Play.FlatSpot(_game.Start, off + 20f * k, 0f, 0.35f, span: span); // (its own ground: a cratered world has none flat for twice that)
            float gap = stands.Legs.Count == 0 ? 0f : stands.On(Underfoot.Ground(Zone), Basis.Identity, at.X, at.Z)?.Gap ?? float.MaxValue;
            if (best is not { } b || gap < b.Gap) best = (at, gap);
        }
        return best.Value.At;
    }

    /// <summary>Where a craft stands parked on a spot: its origin's height.</summary>
    float Stood(Structure s, Vector3 spot, float heading)
    {
        var stands = new Standing(s, new StructureVessel(s, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);
        return stands.Height(Underfoot.Here(Zone, spot, spot.X, spot.Z, stands.Reach, stands.Pad), new Basis(Vector3.Up, heading), spot.X, spot.Z);
    }

    /// <summary>
    /// STAGING: let go so high over a spot with its power off, a true fall, its legs coming out by themselves as it nears the ground. <paramref name="late"/>: under power, going down as fast as such a fall ends from no higher, so it strikes before its legs are out.
    /// </summary>
    Vessel LetGo(Structure s, float high, Vector3 spot, float heading, bool late)
    {
        Vessel v = Vessel.Spawn(Zone, s, new N3(spot.X, Stood(s, spot, heading) + high, spot.Z), heading, landed: false);
        Fuel(v);
        v.PowerOn = late;
        if (late) v.Body.InParentVelocity = -N3.UnitY * MathF.Sqrt(2f * Zone.Physics.Zone.Strength * high);
        return v;
    }

    /// <summary>
    /// A craft let go watched down till it has lain still two seconds. <paramref name="power"/>: its power is on again once it has struck and stopped (sooner, one that glances off a slope
    /// holds the course it was thrown on, as any craft nobody flies does).
    /// </summary>
    IEnumerable<int> Fell(Vessel v, bool power, Action<float, float, float> came)
    {
        float fastest = 0f, low = float.PositiveInfinity, touched = -1f;
        int t = 0;
        for (int still = 0; t < 60 * 25 && still < 120; t++)
        {
            float before = v.Body.WorldVelocity.Y;
            yield return 0;
            fastest = MathF.Max(fastest, -v.Body.WorldVelocity.Y);
            low = MathF.Min(low, v.Body.WorldPosition.Y);
            if (touched < 0f && (v.Controller is not { Frozen: false, Settling: false } || before < -1f && v.Body.WorldVelocity.Y > before + 0.5f)) touched = t;
            v.PowerOn |= power && touched >= 0f && v.Body.WorldVelocity.Length() < 1f;
            still = v.Controller is { Frozen: true } ? still + 1 : 0;
        }
        came(fastest, low, touched < 0f ? float.NaN : (t - 120 - touched) / 60f);
    }

    /// <summary>One drop, watched, measured and pictured.</summary>
    IEnumerable<int> Drop(Structure s, CraftForm form, float high, Vector3 spot, float heading, float room, string shot, Action<Down> came, string where = "", bool late = false)
    {
        Vessel v = LetGo(s, high, spot, heading, late);
        float fastest = 0f, low = 0f, took = 0f;
        foreach (int x in Fell(v, power: true, (f, l, t) => (fastest, low, took) = (f, l, t))) yield return x;
        List<Foot> feet = Feet(v);
        var down = new Down($"{form} from {high:F0} m at {fastest:F1} m/s{where}", v.Controller is { Frozen: true }, feet, Belly(v), v.Body.WorldPosition.Y - low, room);
        GD.Print($"  ({down.What}{(room > 0f ? $", room to squat by {room:F2} m" : "")}: {(down.Landed ? $"at rest {took:F1} s after it touched down" : "never at rest")}, its hull {down.Belly:F2} m off the ground, {v.Body.WorldPosition.Y - Stood(v.Structure, v.Body.WorldPosition.ToGodot(), MathX.Heading(v.Body.WorldRotation)):F2} m from where it stands parked there, {down.Rose:F2} m over its lowest; {Said(feet)})");
        foreach (int x in Snap(v, shot, near: true)) yield return x;
        came(down);
        Zone.Remove(v);
        for (int i = 0; i < 10; i++) yield return 0;
    }

    /// <summary>
    /// A craft fallen with no power squats, and stays so; then, its power on again and knocked awake as it lies: under a rock it stays as it is, and with somebody and a crate on its
    /// deck and nothing over it, it gets up on its legs and neither is thrown.
    /// </summary>
    IEnumerable<int> HeldOrNot()
    {
        var dice = Rolls.Of(nameof(HeldOrNot));
        Vector3 flat = Play.FlatSpot(_game.Start, 55f, 0f, 0.2f, span: 14f);
        foreach (int x in StandAt(_game, flat)) yield return x;
        Playthrough.Clearing(Zone, flat, 45f);
        Structure s = null;
        (Int3 Person, Int3 Crate) deck = default;
        (Vector3 At, float Heading, float Folds, float Room) spot = default;
        for (int i = 0; i < 15 && s == null; i++) // (the Spine first: its legs fold the most)
            if (Small(new[] { CraftForm.Spine, CraftForm.Tug, CraftForm.Box, CraftForm.TwinBoom, CraftForm.Lifter }[i / 3], dice) is { } rolled && Deck(rolled) is { } room && Roomy(rolled) is { Room: >= Squats } by) (s, deck, spot) = (rolled, room, by);
        if (s == null) { Fail($"SET-UP MISS: no small craft with room on its deck for somebody and a crate, and under it to squat, on {World}"); yield break; }
        float cell = s.Grid.CellSize;

        // Without power.
        Vessel v = LetGo(s, 3f, spot.At, spot.Heading, late: false);
        float low = 0f;
        foreach (int x in Fell(v, power: false, (_, l, _) => low = l)) yield return x;
        N3 lies = v.Body.WorldPosition;
        List<Foot> feet = Feet(v);
        float could = v.Controller.Gear.Higher;
        GD.Print($"  (no power: {Said(feet)}; its hull {Belly(v):F2} m off the ground)");
        foreach (int x in Snap(v, "held-no-power", near: true)) yield return x;
        Check(v.Controller is { Frozen: true } && could > 0.1f && lies.Y - low < 0.01f && feet.Where(f => f.Ground < f.Length).All(f => MathF.Abs(f.Wrong) < Off),
            $"a craft with no power stays as it came down, its legs out as far as its ground ({could:F2} m lower than its legs could stand it, {(lies.Y - low) * 100f:F1} cm over its lowest; {Said(feet)})");

        // Under a rock, its power on: knocked awake where it lies, it settles again and would get up.
        N3 top = s.Blocks().SelectMany(b => s.CellsOf(b.pos, b.block)).Select(c => v.Body.WorldPoint(StructureBridge.CellCenter(s, c))).MaxBy(p => p.Y) + N3.UnitY * (cell * 0.5f);
        var ledge = new BoxShape3D { Size = new Vector3(5f, 1.5f, 5f) };
        // Let down onto its hull as it collides (a block needn't fill its cell), then 3 cm off it.
        Vector3 over = new(top.X, top.Y + 2f + ledge.Size.Y * 0.5f, top.Z);
        float down = 6f * Zone.GetWorld3D().DirectSpaceState.CastMotion(new PhysicsShapeQueryParameters3D { Shape = ledge, Transform = new Transform3D(Basis.Identity, over), Motion = Vector3.Down * 6f, CollisionMask = Layers.Hull })[0];
        var rock = new StaticBody3D { Name = "Rock", CollisionLayer = Layers.World, CollisionMask = 0, Position = over + Vector3.Down * (down - 0.03f) };
        rock.AddChild(new CollisionShape3D { Shape = ledge });
        rock.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = ledge.Size }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("5b5148") } });
        Zone.AddChild(rock);
        for (int i = 0; i < 5; i++) yield return 0;
        v.PowerOn = true;
        for (int i = 0; i < 30; i++) yield return 0;
        v.Controller.Wake(v.Body);
        float strayed = 0f;
        for (int i = 0, still = 0; i < 900 && still < 60; i++)
        {
            yield return 0;
            strayed = MathF.Max(strayed, N3.Distance(v.Body.WorldPosition, lies));
            still = v.Controller is { Frozen: true } ? still + 1 : 0;
        }
        GD.Print($"  (under a rock 3 cm over it, {down - 2f:F2} m under the top of its highest cell (a {s.TypeOf(s.Blocks().MaxBy(b => s.CellsOf(b.pos, b.block).Max(c => c.Y)).block).Name}), its power on, knocked awake: {(v.Controller is { Frozen: true } ? "at rest" : "NOT at rest")}, strayed {strayed * 100f:F1} cm at the most; {Said(Feet(v))})");
        foreach (int x in Snap(v, "held-rock", near: true, wide: true)) yield return x;
        Check(v.Controller is { Frozen: true } && v.Powered && strayed < 0.04f, $"one held down by a rock stays as it is ({(v.Controller is { Frozen: true } ? "at rest" : "not at rest")}, {(v.Powered ? "powered" : "NO POWER")}, moved {strayed * 100f:F1} cm at the most)");
        Zone.RemoveChild(rock);
        rock.QueueFree();

        // Somebody and a crate on its deck, nothing over it.
        N3 On(Int3 c) => StructureBridge.CellCenter(s, c) + N3.UnitY * (cell * 0.5f);
        _game.Survivor.PlaceAboard(v, On(deck.Person) + N3.UnitY * 0.05f);
        float side = MathF.Min(cell, 0.6f);
        Body crate = Crate(v.Body.WorldPoint(On(deck.Crate) + N3.UnitY * (side * 0.5f + 0.02f)), side);
        for (int i = 0; i < 90; i++) yield return 0;
        N3 me = _game.Survivor.Body.InParentPosition, box = v.Body.FromWorld(crate.WorldPosition), was = v.Body.WorldPosition;
        foreach (int x in Snap(v, "held-deck-before", near: true, wide: true, face: _game.Survivor.WorldFeet)) yield return x;
        v.Controller.Wake(v.Body);
        float meMoved = 0f, boxMoved = 0f, fastest = 0f, tipped = 0f;
        bool aboard = true;
        for (int i = 0, still = 0; i < 900 && still < 120; i++)
        {
            yield return 0;
            aboard &= _game.Survivor.Aboard == v;
            meMoved = MathF.Max(meMoved, N3.Distance(_game.Survivor.Body.InParentPosition, me));
            boxMoved = MathF.Max(boxMoved, N3.Distance(v.Body.FromWorld(crate.WorldPosition), box));
            fastest = MathF.Max(fastest, MathF.Abs(v.Body.WorldPosition.Y - was.Y) * 60f);
            was = v.Body.WorldPosition;
            tipped = MathF.Max(tipped, MathF.Acos(MathF.Min(1f, MathX.Up(v.Body.WorldRotation).Y)));
            still = v.Controller is { Frozen: true } ? still + 1 : 0;
        }
        feet = Feet(v);
        float rose = v.Body.WorldPosition.Y - lies.Y;
        GD.Print($"  (somebody and a crate on its deck: it rose {rose:F2} m at {fastest:F2} m/s at the most; they moved {meMoved * 100f:F1} cm on it, the crate {boxMoved * 100f:F1} cm; {Said(feet)})");
        foreach (int x in Snap(v, "held-deck", near: true, wide: true, face: _game.Survivor.WorldFeet)) yield return x;
        Check(v.Controller is { Frozen: true } && Folded(feet) <= Folds && rose > 0.1f && fastest > 0.03f, $"with somebody on its deck it gets up on its legs too (rose {rose:F2} m, its legs still folded by {Folded(feet):F2} m at the least)");
        Check(aboard && meMoved < 0.05f && boxMoved < 0.05f && fastest < 0.5f && tipped < 0.01f,
            $"and nothing on it is thrown or tipped: they moved {meMoved * 100f:F1} cm on it{(aboard ? "" : ", and are not aboard")}, a crate {boxMoved * 100f:F1} cm, as it rose at {fastest:F2} m/s at the most, tipped {Mathf.RadToDeg(tipped):F1} degrees");
        _game.Survivor.PlaceOutside((flat + Vector3.Up * 0.3f).ToNumerics());
        Zone.Remove(v);
        for (int i = 0; i < 10; i++) yield return 0;
    }

    /// <summary>Two whole blocks of a craft's top with nothing over them, a block or more apart, where somebody can stand and a crate lie; null without.</summary>
    static (Int3 Person, Int3 Crate)? Deck(Structure s)
    {
        var tops = s.Blocks().Where(b => s.TypeOf(b.block).IsArmor && s.ShapeOf(b.block).IsCube && Enumerable.Range(1, 6).All(n => !s.Has(b.pos + new Int3(0, n, 0)))).Select(b => b.pos).OrderBy(p => p.X * p.X + p.Z * p.Z).ToList();
        foreach (Int3 person in tops)
            foreach (Int3 crate in tops)
                if (Math.Abs(person.X - crate.X) + Math.Abs(person.Z - crate.Z) >= 3) return (person, crate);
        return null;
    }

    /// <summary>STAGING: a crate of 100 kg let down at a point of the world.</summary>
    Body Crate(N3 at, float side) => Crate(Zone, at, side, System.Numerics.Quaternion.Identity, out _);

    internal static Body Crate(SurfaceZone zone, N3 at, float side, System.Numerics.Quaternion turned, out Node3D node)
    {
        Body b = zone.Physics.Register(new BodySpec
        {
            Kind = BodyKind.Crate, Motion = GalHack.Physics.Motion.Free, Label = "crate", Mass = 100f, DragArea = side * side, Density = 450f,
            Shape = StuckShape.Box(side), Position = at, Rotation = turned,
        });
        var n = new RigidBody3D { Name = $"Crate{b.Id}", CollisionLayer = Layers.Props, CollisionMask = Layers.PropMask };
        n.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = Vector3.One * side } });
        n.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = Vector3.One * side }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("e85d04") } });
        zone.AddChild(n);
        zone.Host.Bind(b, new FreeBinding(n, b)).Teleport();
        node = n;
        return b;
    }

    // ---- Parked -------------------------------------------------------------------------------------------------

    /// <summary>The world's rays, counted for some of its bodies.</summary>
    sealed class Counted(IWorldQuery real, HashSet<Body> of) : IWorldQuery
    {
        public long Rays;
        public bool Ray(N3 from, N3 to, uint mask, Body exclude, out RayHit hit)
        {
            if (exclude != null && of.Contains(exclude)) Rays++;
            return real.Ray(from, to, mask, exclude, out hit);
        }
    }

    /// <summary>Twenty craft parked, some of them where the ground is solid and some where it isn't yet: what they do a tick while nothing changes, and as somebody comes by.</summary>
    IEnumerable<int> Parked(Structure plan)
    {
        const int Many = 20;
        Vector3 start = _game.Survivor.WorldFeet;
        float reach = RoughGroundSweep.Reach(plan);
        List<Vector3> wayOut = _game.Bunker.WayOut(_game.PodOf(_game.Local)).ToList(); // (none stands on it: it is walked further on)
        var parked = new List<Vessel>();
        for (int i = 0; i < 400 && parked.Count < Many; i++)
        {
            float a = i * 2.4f, d = 14f + 7f * MathF.Sqrt(i);
            var at = new Vector3(start.X + MathF.Cos(a) * d, 0f, start.Z + MathF.Sin(a) * d);
            if (Wet(at) || parked.Any(o => new Vector2(o.Body.WorldPosition.X - at.X, o.Body.WorldPosition.Z - at.Z).Length() < 2f * reach + 1f)
                || wayOut.Any(o => new Vector2(o.X - at.X, o.Z - at.Z).Length() < reach + 2f)) continue;
            parked.Add(Vessel.Spawn(Zone, Copy(plan), new N3(at.X, Stood(plan, at, a), at.Z), a, landed: true)); // STAGING: parked there
        }
        // Any that stirs is named: when, how it stood, and what the world told of on that tick.
        var stirred = new Dictionary<Vessel, string>();
        string told = "";
        int tick = 0;
        void Rescued(RescueInfo r) => told += $"; {r.Body.Label} lifted {r.To.Y - r.From.Y:F2} m out of {r.Inside}";
        void Changed(Region r) => told += $"; changed from {r.Min:F1} to {r.Max:F1}";
        void Struck(ImpactInfo i) => told += $"; {i}";
        void Watch()
        {
            tick++;
            foreach (Vessel v in parked)
                if (v.Controller is not { Frozen: true } && !stirred.ContainsKey(v))
                    stirred[v] = $"[{parked.IndexOf(v)}] on tick {tick} at {v.Body.WorldPosition:F1}, {v.Body.WorldPosition.Y - Stood(v.Structure, v.Body.WorldPosition.ToGodot(), MathX.Heading(v.Body.WorldRotation)):F2} m over where it stands, {v.Body.WorldVelocity.Length():F2} m/s, on a floor {v.Body.OnFloor}, {(v.PendingShapes > 0 ? $"{v.PendingShapes} shapes to come, " : "")}{(Wet(v.Body.WorldPosition.ToGodot()) ? "in water, " : "")}{Said(Feet(v))}{told}";
            told = "";
        }
        Zone.Physics.Rescued += Rescued;
        Zone.Physics.RegionChanged += Changed;
        Zone.Physics.Impact += Struck;
        // STAGING: set down among trees they break them, and a tree gone wakes what is near: one that is left awake where the ground isn't solid hangs there till it is. It is set down again, the trees gone.
        int again = 0;
        for (int round = 0; round < 4; round++)
        {
            foreach (int x in Play.Drive.Wait(240)) { Watch(); yield return x; }
            if (round == 3 || parked.All(v => v.Controller is { Frozen: true })) break;
            for (int i = 0; i < parked.Count; i++)
            {
                if (parked[i].Controller is { Frozen: true }) continue;
                var (at, heading) = (parked[i].Body.WorldPosition.ToGodot(), MathX.Heading(parked[i].Body.WorldRotation));
                Zone.Remove(parked[i]);
                parked[i] = Vessel.Spawn(Zone, Copy(plan), new N3(at.X, Stood(plan, at, heading), at.Z), heading, landed: true);
                again++;
            }
        }
        IWorldQuery real = Zone.Physics.Query;
        var counted = new Counted(real, parked.Select(v => v.Body).ToHashSet());
        Zone.Physics.Query = counted;
        long Steps() => parked.Sum(v => v.Controller.SimulatedTicks);
        long before = Steps();
        double ms = 0;
        for (int i = 0; i < 300; i++) { yield return 0; Watch(); ms += Zone.Host.LastStepMs; }
        long rays = counted.Rays, steps = Steps() - before;
        Zone.Physics.Rescued -= Rescued;
        Zone.Physics.RegionChanged -= Changed;
        Zone.Physics.Impact -= Struck;
        foreach (string how in stirred.Values) GD.Print($"  (stirred: {how})");
        // Somebody walks out past them and back: their ground's edge goes with them.
        counted.Rays = 0;
        int columns = Zone.Streamer.Arrivals.Applied.GetValueOrDefault("ColumnArrival").Count, ticks = 0;
        Vector3 far = start + new Vector3(90f, 0f, 0f);
        foreach (int x in Play.Drive.WalkTo(far, 2f, 60f, dig: false)) { ticks++; yield return x; }
        columns = Zone.Streamer.Arrivals.Applied.GetValueOrDefault("ColumnArrival").Count - columns;
        Zone.Physics.Query = real;
        GD.Print($"  ({parked.Count} parked{(again > 0 ? $", {again} of them set down again" : "")}: {rays} rays and {steps} steps of theirs in 300 ticks, the physics {ms / 300:F3} ms a tick; as somebody walked {(_game.Survivor.WorldFeet - start).Length():F0} m by them, {counted.Rays} rays in {ticks} ticks for the {columns} columns of ground that came in)");
        Check(parked.Count == Many && parked.All(v => v.Controller is { Frozen: true }) && rays == 0 && steps == 0,
            $"twenty craft parked look at nothing and move nothing while nothing changes ({parked.Count} parked, {parked.Count(v => v.Controller is { Frozen: true })} at rest, {rays} rays and {steps} steps of theirs in 300 ticks)");
        foreach (Vessel v in parked) Zone.Remove(v);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
    }

    // ---- Pictures -----------------------------------------------------------------------------------------------

    /// <summary>--shots=folder: a craft's legs from low beside them, the one furthest out or folded nearest; <paramref name="near"/>: the sleeper is by it, its near ground drawn; <paramref name="wide"/>: all of the craft; <paramref name="face"/>: from the side of this point on it, over its deck.</summary>
    IEnumerable<int> Snap(Vessel v, string name, bool near, bool wide = false, Vector3? face = null)
    {
        if (Arg("shots") is not { } dir || DisplayServer.GetName() == "headless") yield break;
        System.IO.Directory.CreateDirectory(dir);
        foreach (int x in Harness.Noon(Zone, v.Body.WorldPosition.ToGodot())) yield return x;
        Vector3 middle = v.Body.WorldPosition.ToGodot(), foot = middle;
        if (v.Controller?.Gear is { Count: > 0 } gear)
        {
            float Off(int i) { Vector3 h = v.Body.WorldPoint(gear.Leg(i).Hip).ToGodot(); return h.Y - gear.Reach(i) - Zone.Grounds.Natural(h.X, h.Z); }
            foot = v.Body.WorldPoint(gear.Leg(Enumerable.Range(0, gear.Count).MaxBy(i => MathF.Abs(Off(i)))).Hip).ToGodot();
        }
        foot.Y = Zone.Grounds.Natural(foot.X, foot.Z);
        // From outside it, where nothing of the ground comes over the line to the foot.
        Vector3 away = ((face ?? foot) - middle) with { Y = 0f };
        float round = away.LengthSquared() > 0.01f ? MathF.Atan2(away.Z, away.X) : 0f;
        Vector3 Eye(int k)
        {
            float a = round + k * 0.35f;
            Vector3 p = (wide ? middle : foot) + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * (wide ? RoughGroundSweep.Reach(v.Structure) + 6f : 5f);
            return p with { Y = MathF.Max(Zone.Grounds.Natural(p.X, p.Z), foot.Y) + (face is { } deck ? deck.Y - foot.Y + 2f : wide ? 2.5f : 0.9f) };
        }
        Vector3 mid = wide ? middle with { Y = face is { } level ? level.Y + 1f : foot.Y + 2.5f } : foot + Vector3.Up * 0.9f;
        Vector3 eye = Eye(new[] { 1, -1, 2, -2, 3, -3, 0 }.MinBy(k => { Vector3 e = Eye(k); return Enumerable.Range(1, 8).Max(i => { Vector3 p = e.Lerp(mid, i / 9f); return Zone.Grounds.Natural(p.X, p.Z) - p.Y; }); }));
        var lamp = new OmniLight3D { Position = eye + Vector3.Up * 1.5f, OmniRange = 22f, LightEnergy = 2.5f }; // (a high latitude's noon is dim)
        Zone.AddChild(lamp);
        _game.Visor.Visible = false;
        _game.FixedCamera = new Transform3D(Basis.LookingAt(mid - eye, Vector3.Up), eye);
        for (int i = 0; i < (near ? 60 : 180); i++) yield return 0;
        string file = $"{dir}/{World.Kind}-{name.ToLowerInvariant()}.png";
        Image shot = GetViewport().GetTexture().GetImage();
        shot.Resize(800, 450);
        GD.Print(shot.SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
        lamp.QueueFree();
    }
}
