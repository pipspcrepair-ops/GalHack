using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Arms;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using Wildlife;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Creatures as bodies you meet and shoot, each set down by hand where its check begins (printed), the wild held still and
/// emptied round the sleeper on open ground by the bunker. A flyer of the world's fauna, picked from the run's seed, 10 m off in
/// clear air: a shot lands, its ring flashes at the reticle, its blood shows, the sound direction marker (off by default) marks the shot, and shot down it lies
/// where it fell as a container with nothing drawn round it. A head takes a hit harder than a body. The biggest walker stands in
/// capsules from its own body and is solid across its torso; a walker you can't walk under blocks you; a vessel
/// knocks a small one aside; the surface's creatures keep day and night. In a place of the
/// world, a hunter set down a few metres off gives its tell before it strikes, and a bite knocks the view. Down in one of the
/// planet's caves (the nearest chamber found under the ground), something lives in it.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/CreatureShotTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class CreatureShotTest : FocusScene
{
    protected override double WatchdogMinutes => 10;

    Game.Game _game;
    Driver _drive;
    WildlifePatch W => _game.Zone.Wildlife;

    protected override IEnumerable<int> Scenario()
    {
        var seat = new PlaceSeat();
        foreach (int x in PlaceSeat.Up(this, seat, World)) yield return x;
        (_game, _drive) = (seat.Game, seat.Drive);
        _game.Survivor.PlaceOutside((_game.Bunker.Outside + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        GD.Print("  (set-up: the sleeper on open ground by the bunker; the wild held still and emptied round them; creatures set down by hand)");
        W.Frozen = true;
        foreach (Creature c in W.Sim.Creatures.ToList()) W.Sim.Remove(c);
        PlanetFauna fauna = FaunaOf(_game);

        foreach (int x in Flyer(fauna)) yield return x;
        foreach (int x in Walkers(fauna)) yield return x;
        Check(W.Sim.ActivityCycles && W.Tells != null, $"the surface's creatures keep day and night (their rest sites: {W.Sim.RestSites.Count}), and its tells are drawn");
        foreach (int x in Hunter(seat)) yield return x;
        foreach (int x in Cave()) yield return x;
        _game.QueueFree();
        yield return 0;
    }

    /// <summary>The world's own fauna, as its creatures are rolled (any test may set one down).</summary>
    public static PlanetFauna FaunaOf(Game.Game game) => new FaunaGenerator(game.Zone.Data.Wildlife.Fauna).Generate(game.Zone.Planet.Spec.Seed, 0.25f, bloom: false);

    /// <summary>The biggest walker of a fauna.</summary>
    public static Species Biggest(PlanetFauna fauna) => fauna.Species.Where(s => !s.Flies && s.Rig == RigKind.Legged).OrderByDescending(s => s.Body.Size).First();

    Vector3 Feet => _game.Survivor.WorldFeet;

    /// <summary>A point on the ground this far ahead of the sleeper (and to the side), as the patch has it.</summary>
    Vector3 Spot(Vector3 toward, float ahead, float side = 0f) => W.PatchLocal(_game.Zone.Grounds.NaturalAt(Feet.X + toward.X * ahead - toward.Z * side, Feet.Z + toward.Z * ahead + toward.X * side));

    /// <summary>Its rig posed where it is: its view poses it, a few creatures a frame.</summary>
    static bool Posed(Creature c) => c.Rig is { HitCount: > 0 } r && r.BoundsCenter.DistanceTo(c.Position) < r.BoundsRadius + 1f;

    IEnumerable<int> UntilPosed(Creature c)
    {
        for (int i = 0; i < 180 && !Posed(c); i++) yield return 0;
    }

    /// <summary>How near its middle the feet may come walking into a creature, m: its body's half-width (round it is the way past).</summary>
    static float BodyOf(Creature c) => MathF.Max(0.2f, c.Species.Stats.Radius * 0.5f);

    /// <summary>Walking straight at a creature set down ahead and on past it (at a walk): the nearest the feet came to its middle, m, as it really stands.</summary>
    IEnumerable<int> WalkInto(Creature c, Vector3 toward, Action<float> nearest)
    {
        float near = float.MaxValue;
        Vector3 past = W.WorldOf(c) + toward * 3f;
        foreach (int x in _drive.WalkStraight(past, 0.5f, 360))
        {
            Vector3 w = W.WorldOf(c);
            near = MathF.Min(near, new Vector2(Feet.X - w.X, Feet.Z - w.Z).Length());
            yield return x;
        }
        nearest(near);
    }

    /// <summary>
    /// A flyer 10 m off at about eye height in clear air (the way out from the eye with the most open sky: no ground or block on a
    /// line to it): a shot lands and its blood shows; the sound direction marker marks the shot; shot down, it lies where it fell.
    /// </summary>
    IEnumerable<int> Flyer(PlanetFauna fauna)
    {
        // One that leaves a body where it falls if the world has one; else a swarm, which goes in a burst. A world with none: one of
        // a fauna rolled for another seed (printed; a creature is put down by its species, whatever world it is of).
        List<Species> Wings(PlanetFauna f) => f.Species.Where(s => s.Flies && s.Rig != RigKind.Swarm).ToList() is { Count: > 0 } w ? w : f.Species.Where(s => s.Flies).ToList();
        var wings = Wings(fauna);
        for (ulong k = 1; k <= 8 && wings.Count == 0; k++)
        {
            wings = Wings(new FaunaGenerator(_game.Zone.Data.Wildlife.Fauna).Generate(_game.Zone.Planet.Spec.Seed ^ (k * 0x9E3779B97F4A7C15UL), 0.25f, bloom: false));
            if (wings.Count > 0) GD.Print($"  (TEST: no flyer in this world's fauna: one of a fauna rolled for another seed, the {k}th tried)");
        }
        if (wings.Count == 0) { new Wanted("flyer in the world's fauna or 8 others rolled").Lacked(World.ToString()); yield break; }
        Species wing = Pick(wings);
        bool swarm = wing.Rig == RigKind.Swarm;
        var space = _game.Zone.GetWorld3D().DirectSpaceState;
        Vector3 eye = _game.Survivor.WorldEye();
        Vector3? clear = null;
        for (int a = 0; a < 16 && clear == null; a++)
        {
            Vector3 at = eye + new Vector3(MathF.Cos(a * MathF.Tau / 16f), 0f, MathF.Sin(a * MathF.Tau / 16f)) * 10f + Vector3.Up * 1.5f;
            bool open = space.IntersectRay(PhysicsRayQueryParameters3D.Create(eye, at + (at - eye).Normalized() * 2f, Layers.World | Layers.Hull | Layers.Props)).Count == 0;
            if (open && at.Y - _game.Zone.Grounds.Natural(at.X, at.Z) > 2.5f) clear = at;
        }
        if (clear is not Vector3 air) { new Wanted("way out from the eye with 10 m of clear air").Lacked(World.ToString()); yield break; }
        Creature flyer = W.Sim.Spawn(wing, W.PatchLocal(air));
        // Held in the air where it was set down (printed): a glider glides on, held still or not, and the shot is what is under test.
        GD.Print($"  (set-up: a {wing.CommonName} held in the air {air.DistanceTo(eye):F1} m off)");
        void Pin() { flyer.Position = W.PatchLocal(air); flyer.Velocity = Vector3.Zero; }
        for (int i = 0; i < 20; i++) { Pin(); yield return 0; }
        for (int i = 0; i < 180 && !Posed(flyer); i++) { Pin(); yield return 0; }
        bool offByDefault = !new AudioSettings().SoundDirection;
        _game.Audio?.SetDirection(true);
        int marked = _game.Visor.CuesMarked, bursts = _game.Zone.Blood.Bursts;
        float hp = flyer.Health;
        GD.Print("  (set-up: a line rifle given, loaded, in hand: the Sleeper tool's arc reaches 9 m)");
        WeaponDef rifle = WeaponTest.Arm(_game, "line-rifle");
        // At the middle of its biggest hit sphere, then of its bounds, in turn (a glider's bounds are mostly wing; another's biggest
        // sphere can be a wing): as a player tries again, three shots at most, a rifle's cycle apart.
        Vector3 Aim(int shot)
        {
            if (flyer.Rig == null) return W.FromPatch(flyer.Position);
            Vector4 b = new(flyer.Rig.BoundsCenter.X, flyer.Rig.BoundsCenter.Y, flyer.Rig.BoundsCenter.Z, 0f);
            if (shot % 2 == 0) for (int i = 0; i < flyer.Rig.HitCount; i++) if (flyer.Rig.Hits[i].W > b.W) b = flyer.Rig.Hits[i];
            return W.FromPatch(new Vector3(b.X, b.Y, b.Z));
        }
        int shots = 0, confirms = _game.Arms.Confirms;
        bool ring = false;
        for (; shots < 3 && flyer.Health >= hp && !flyer.Dead; shots++)
        {
            if (shots > 0) for (int i = 0; i < 45; i++) { Pin(); yield return 0; } // (the rifle worked again)
            int n = shots;
            foreach (int x in WeaponTest.Shoot(_drive, rifle, () => Aim(n))) { Pin(); ring |= _game.Visor.RingShowing; yield return x; }
            for (int i = 0; i < 30; i++) { if (!flyer.Dead) Pin(); ring |= _game.Visor.RingShowing; yield return 0; }
        }
        Check(flyer.Health < hp || flyer.Dead, $"a {wing.CommonName} 10 m off in clear air: a shot lands ({shots} fired; {hp:F0} to {flyer.Health:F0} health; its rig {flyer.Rig?.BoundsCenter.DistanceTo(flyer.Position):F1} m from it, {flyer.Rig?.BoundsRadius:F1} m round, {W.FromPatch(flyer.Position).DistanceTo(_game.Survivor.WorldEye()):F1} m from the eye)");
        Check(ring && _game.Arms.Confirms > confirms, $"and the hit shows at the reticle: its ring flashes ({_game.Arms.Confirms - confirms} hits confirmed)");
        Check(_game.Zone.Blood.Bursts > bursts, $"and its blood shows: {_game.Zone.Blood.Bursts - bursts} spurts where it landed, {_game.Zone.Blood.Splats} splats on the ground under it");
        Check(offByDefault && _game.Visor.CuesMarked > marked, $"the sound direction marker is off by default, and once on it marks the shot ({_game.Visor.CuesMarked - marked} marked{(_game.Audio == null ? "; no audio in this game" : "")})");
        _game.Audio?.SetDirection(false);
        // Shot down: a body where it fell, a container, nothing drawn round it.
        for (int s = 0; s < 12 && !flyer.Dead && !flyer.Removed; s++)
        {
            for (int i = 0; i < 45; i++) { if (!flyer.Dead) Pin(); yield return 0; } // (the rifle worked again)
            int n = s;
            foreach (int x in WeaponTest.Shoot(_drive, rifle, () => Aim(n))) { if (!flyer.Dead) Pin(); yield return x; }
        }
        foreach (int x in _drive.Wait(60)) yield return x;
        Slice.Items.Lootable body = _game.Zone.Loot.All.FirstOrDefault(l => l.Creature == flyer);
        if (swarm) Check(flyer.Dead && flyer.Removed && body == null, $"shot down, a swarm goes in a burst and leaves no body ({(flyer.Dead ? "dead" : $"{flyer.Health:F0} health left")}, {(flyer.Removed ? "gone" : "still there")})");
        else Check(flyer.Dead && body != null && body.Node.GetNodeOrNull("Ring") == null, $"shot down, it lies where it fell, a container with nothing drawn round it ({(flyer.Dead ? "dead" : $"{flyer.Health:F0} health left")}; {body?.Name}, {body?.Storage.Contents.Total} items)");
    }

    /// <summary>The walkers: the biggest stands in capsules and is solid across its torso; a head hit counts more; one you can't walk under blocks you; a vessel knocks a small one aside.</summary>
    IEnumerable<int> Walkers(PlanetFauna fauna)
    {
        Vector3 toward = ((_game.Bunker.Outside - _game.Bunker.StairTop) with { Y = 0f }).Normalized();
        // A big one, the torso at head height: you can't walk through it.
        Species big = Biggest(fauna);
        Creature giant = W.Sim.Spawn(big, Spot(toward, 8f));
        foreach (int x in _drive.Wait(30)) yield return x;
        foreach (int x in UntilPosed(giant)) yield return x;
        float chest = giant.Rig.Hits[0].Y + W.Origin.Y - _game.Zone.Grounds.Natural(W.FromPatch(giant.Position).X, W.FromPatch(giant.Position).Z);
        Check(_game.Zone.Wildlife.Bodies.InUse >= 3, $"a {big.CommonName} ({big.Body.Size:F1} m long) stands in {_game.Zone.Wildlife.Bodies.InUse} capsules from its own body, torso {chest:F1} m up");
        Vector3 torso = W.FromPatch(new Vector3(giant.Rig.Hits[0].X, giant.Rig.Hits[0].Y, giant.Rig.Hits[0].Z));
        var q = PhysicsRayQueryParameters3D.Create(torso - toward * 4f - Vector3.Right * 0.01f, torso + toward * 4f, Layers.Props);
        Check(_game.Zone.GetWorld3D().DirectSpaceState.IntersectRay(q).Count > 0, $"solid across its torso at {chest:F1} m (a giant is solid where you see it, not just to 1.6 m)");
        W.Sim.Remove(giant); // (walked at, the biggest is often walked under: walking into one you can't walk under is below)

        // A head takes a hit harder than a body (a hit location that counts).
        Creature target = W.Sim.Spawn(big, Spot(toward, 9f));
        foreach (int x in _drive.Wait(5)) yield return x;
        foreach (int x in UntilPosed(target)) yield return x;
        float headR = big.Body.HeadSize * 0.6f;
        Vector4? head = null;
        for (int i = 0; i < target.Rig.HitCount; i++) if (MathF.Abs(target.Rig.Hits[i].W - headR) < 1e-3f) head = target.Rig.Hits[i];
        if (head is not Vector4 h4) Fail($"the {big.CommonName}'s rig has a head among its {target.Rig.HitCount} hit spheres ({headR:F2} m round)");
        else Check(W.HitScale(target, W.FromPatch(new Vector3(h4.X, h4.Y, h4.Z))) > 1f && W.HitScale(target, W.FromPatch(new Vector3(target.Rig.Hits[0].X, target.Rig.Hits[0].Y, target.Rig.Hits[0].Z))) == 1f, "a hit on the head counts half as much again as one on the body");
        W.Sim.Remove(target);

        // A walker you can't walk under or step up onto (of the world's fauna, the lowest bodied) blocks you too.
        float step = _game.Zone.Physics.Rules.Walking.StepHeight;
        Species mid = fauna.Species.Where(s => !s.Flies && s.Rig != RigKind.Swarm && s.Body.Size > 0.8f && s.BodyHeight > step && s.BodyHeight < Slice.Player.Survivor.Height).OrderBy(s => s.BodyHeight).FirstOrDefault(); // (the lowest: one you can't walk under)
        if (mid == null) Fail($"a walker of the world's fauna you can't walk under or step onto ({string.Join(", ", fauna.Species.Where(s => !s.Flies).Select(s => $"{s.CommonName} {s.Body.Size:F1} m, {s.BodyHeight:F1} m up"))})");
        else
        {
            Creature c = W.Sim.Spawn(mid, Spot(toward, 4f));
            foreach (int x in _drive.Wait(10)) yield return x;
            foreach (int x in UntilPosed(c)) yield return x;
            float near = 0f;
            foreach (int x in WalkInto(c, toward, n => near = n)) yield return x;
            Check(near > BodyOf(c), $"a {mid.CommonName} blocks you too: you came no nearer than {near:F2} m to its middle (its body {BodyOf(c):F2} m; {(Posed(c) ? "posed" : "its rig never posed")}, {c.Rig?.HitCount} hit spheres, {_game.Zone.Wildlife.Bodies.InUse} shape parts in use)");
            W.Sim.Remove(c);
        }
        _game.Survivor.PlaceOutside((_game.Bunker.Outside + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.Wait(20)) yield return x;

        // A vessel hits a small creature: knocked aside, and the vessel takes the formula's share.
        Species small = fauna.Species.Where(s => !s.Flies && s.Rig != RigKind.Swarm).OrderBy(s => s.Body.Size).First();
        foreach (Creature c in W.Sim.Creatures.ToList()) W.Sim.Remove(c); // (the patch fills again as it goes: nothing else in the vessel's way)
        Creature critter = W.Sim.Spawn(small, Spot(toward, 14f, 6f));
        foreach (int x in _drive.Wait(5)) yield return x;
        Vector3 was = W.FromPatch(critter.Position);
        Slice.Vessels.Vessel skiff = Slice.Vessels.Vessel.Spawn(_game.Zone, TestRows.Ours(_game.Zone.Data.Blueprint(_game.Zone.Data.Rules.Build.StarterBlueprint)), (was - toward * 9f + Vector3.Up * 0.8f).ToNumerics(), 0f, landed: false);
        int hits = _game.Zone.Wildlife.Bodies.VesselHits;
        for (int t = 0; t < 90 && !critter.Dead && W.FromPatch(critter.Position).DistanceTo(was) < 0.5f; t++)
        {
            // At the creature's middle: on a slope the ground lifts a vessel held to a level course clean over it, and one aimed at its feet ploughs in short of it.
            skiff.Body.Velocity = ((W.FromPatch(critter.Rig?.BoundsCenter ?? critter.Position) - skiff.Body.Position.ToGodot()).Normalized() * 18f).ToNumerics();
            yield return 0;
        }
        foreach (int x in _drive.Wait(5)) yield return x;
        Check(_game.Zone.Wildlife.Bodies.VesselHits > hits && (critter.Dead || W.FromPatch(critter.Position).DistanceTo(was) > 0.5f), $"a vessel hits a {small.CommonName}: knocked aside {W.FromPatch(critter.Position).DistanceTo(was):F1} m{(critter.Dead ? ", dead" : "")}, the vessel takes {skiff.Body.Damage:F2} ({_game.Zone.Wildlife.Bodies.VesselHits - hits} hits; {W.Sim.Creatures.Count(c => !c.Removed)} creatures about{(critter.Removed ? ", it taken away" : "")})");
    }

    /// <summary>
    /// In a place of the world (the sleeper at its way in, its own creatures held still), a hunter that gives tells set down 5 to
    /// 10 m off on the way in's storey and let loose: its tell comes at you before it strikes, every bite is by one that warned
    /// first, and a bite knocks the view. Health is kept up (printed): the bites are what is under test, not surviving them.
    /// </summary>
    IEnumerable<int> Hunter(PlaceSeat seat)
    {
        // A place nobody lives in, with creatures' rooms in it (some are silent): up to four of the world's as rolled.
        var wanted = new Wanted("place nobody lives in with creatures in it", tries: 4);
        Place place = null;
        DeepSite s = null;
        ISolidSpace rooms = null;
        foreach (PoiSite p in Shuffled(_game).Where(q => q.Instance.Townsfolk == null))
        {
            if (!wanted.Again) break;
            foreach (int x in seat.Arrive(p)) yield return x;
            for (int i = 0; i < 240 && seat.Place?.Memory.Fauna?.Site == null; i++) yield return 0;
            s = seat.Place?.Memory.Fauna?.Site;
            rooms = s?.Sim.Creatures.FirstOrDefault()?.Space;
            if (rooms == null) { wanted.Lacked($"{p.Name} [{p.Family.Id}], {World}"); continue; }
            place = seat.Place;
            wanted.Have();
        }
        if (place == null) yield break;
        PoiSite site = seat.Site;
        var nav = place.Nav();
        var walk = new PlaceWalk(_game, _drive);
        var here = walk.Here(place, nav);
        var cell = nav.Reachable(here).Where(q => q.Y == here.Y && new Vector2(q.X - here.X, q.Z - here.Z).Length() is > 5f and < 10f).OrderBy(_ => Rolled.Next()).FirstOrDefault(PoiGenerator.Gen.Int3.Zero);
        if (cell == PoiGenerator.Gen.Int3.Zero) { new Wanted($"floor 5 to 10 m from the {site.Family.Id}'s way in").Lacked(World.ToString()); yield break; }
        Species prowler = _game.Places.Fauna.Fauna.For(DeepRole.Prowler, PoiTheme.Industrial, 0);
        prowler = _game.Places.Fauna.Fauna.Fitted(prowler, 1.5f, 3f) ?? prowler;
        GD.Print($"  (set-up: a {prowler.CommonName} set down at {cell} of the {site.Family.Id}, {new Vector2(cell.X - here.X, cell.Z - here.Z).Length():F1} m from the sleeper, facing them; the place's own creatures held still; health kept up)");
        foreach (Creature c in s.Sim.Creatures.ToList()) s.Sim.Remove(c);
        Creature hunter = s.Sim.SpawnIn(prowler, rooms, new Vector3(cell.X + 0.5f, cell.Y + 0.3f, cell.Z + 0.5f));
        hunter.Facing = SpaceMath.Frame(new Vector3(here.X + 0.5f, cell.Y, here.Z + 0.5f) - hunter.Position, Vector3.Up);
        int tells = 0, bites = 0, untold = 0;
        var warned = new HashSet<Creature>();
        s.Told += e => { if (e.Target == s.FrameOf(_game.Local.Target)) { tells++; warned.Add(e.Creature); } };
        W.Telegraphed += e => warned.Add(e.Creature);
        W.Attacked += e => { if (e.Hit) { bites++; if (!warned.Contains(e.Creature)) untold++; } };
        float jolt = _game.Hands.PeakJolt;
        W.Frozen = false;
        for (int t = 0; t < 1800 && bites == 0; t++) { TopUp(); yield return 0; }
        W.Frozen = true;
        Check(tells > 0 && bites > 0 && untold == 0, $"a {prowler.CommonName} set down in the {site.Family.Id}: {tells} tells aimed at you, {bites} bites, each by one that warned first ({untold} not)");
        Check(bites == 0 || _game.Hands.PeakJolt > jolt, $"a bite knocks the view: {_game.Hands.PeakJolt:F2}");
        s.Sim.Remove(hunter);
    }

    void TopUp() => _game.Suit.Vitals.Health = _game.Suit.Sim.Data.Vitals.Health.Max;

    /// <summary>A cave: the planet's own chamber nearest the start (from the ground's density), the sleeper set down in it: something lives in it.</summary>
    IEnumerable<int> Cave()
    {
        Vector3 c0 = _game.Bunker.Outside; // (round the start, wherever the walk before left the sleeper)
        var source = _game.Zone.Planet.Source;
        var tried = new List<Vector3>();
        // Something living in a cave round you (a cave's spawns are never in your sight: one can be filled with nothing, so the next).
        int Living() => W.Sites.Where(s => s.GetParent() == _game.Caves && s.GlobalPosition.DistanceTo(Feet) < 40f).Sum(s => s.Sim.Creatures.Count);
        for (float r = 20f; r < 900f && Living() == 0 && tried.Count < 8; r += 12f)
            for (int a = 0; a < 24 && Living() == 0 && tried.Count < 8; a++)
            {
                float px = c0.X + MathF.Cos(a * MathF.Tau / 24f) * r, pz = c0.Z + MathF.Sin(a * MathF.Tau / 24f) * r, h = _game.Zone.Grounds.Natural(px, pz);
                int x = (int)MathF.Floor((float)Planets.Gen.Mathx.WrapX(px, _game.Zone.Planet.Width)), z = (int)MathF.Floor((float)Planets.Gen.Mathx.Wrap(pz, _game.Zone.Planet.Height));
                for (float d = 6f; d < 34f; d += 1f)
                {
                    int y = (int)MathF.Floor(h - d);
                    // A floor with head room and room about it (a chamber, not a crack: the finder fills the roomiest round you).
                    if (!(source.CellDensity(x, y - 1, z) > 0f && Enumerable.Range(0, 4).All(k => source.CellDensity(x, y + k, z) < 0f)
                          && new[] { (2, 0), (-2, 0), (0, 2), (0, -2) }.All(o => source.CellDensity(x + o.Item1, y + 1, z + o.Item2) < 0f))) continue;
                    // A chamber under a place or too shallow to count as underground: the next one out, as a player would try.
                    if (tried.Any(t => t.DistanceTo(new Vector3(px, y, pz)) < 50f)) break;
                    tried.Add(new Vector3(px, y, pz));
                    _game.Survivor.PlaceOutside(new Vector3(px, y + 0.4f, pz).ToNumerics());
                    int found = _game.Caves.Found;
                    for (int i = 0; i < 600 && _game.Caves.Found == found; i++) yield return 0;
                    // (Its creatures are put down on a worker once it is found: by the clock.)
                    for (var sw = System.Diagnostics.Stopwatch.StartNew(); _game.Caves.Found > found && sw.Elapsed.TotalSeconds < 10 && Living() == 0;) yield return 0;
                    break;
                }
            }
        if (tried.Count == 0) { new Wanted("cave within 900 m of the start").Lacked(World.ToString()); yield break; }
        Check(_game.Caves.Found > 0 && Living() > 0, $"set down in a chamber of the planet's own (the {tried.Count} tried, the last {tried[^1].DistanceTo(c0):F0} m off), it is found round you and something lives in it: {Living()} creatures, {_game.Caves.Found} caves found; the search took {_game.Caves.WorstMs:F1} ms at worst, on a worker");
    }
}
