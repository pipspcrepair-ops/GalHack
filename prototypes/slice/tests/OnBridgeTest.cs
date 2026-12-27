using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Terrain;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.World;
using PlanetSurface.Infra;
using Slice.Construction;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N3 = System.Numerics.Vector3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A craft stands on a bridge's deck as on any ground (the owner, 24 Dec: a bridge's deck is a place to land too). A ship that flies itself set down there with nobody near, on
/// the plan's word for where the deck is, is still there, to a hair, when somebody walks up to it and the deck turns solid under it. A player's parked ship stays on it when a block
/// is built on it, a blueprint set down on it by the projector is built there, and PLACE pressed on it puts the craft on it: none ends on the ground underneath. And pressed or projected under a bridge too low for it, no craft goes down
/// with its top through the deck.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/OnBridgeTest.tscn [-Extra '--seed=N','--type=K','--shots=folder'] [-Window]
/// </summary>
public partial class OnBridgeTest : FocusScene
{
    protected override double WatchdogMinutes => 40;

    /// <summary>How far under a deck its ground lies at least, m; and how far a craft standing on it may stir, m.</summary>
    const float Deep = 3.5f, Stirs = 0.03f;

    Game.Game _game;
    SurfaceZone Zone => _game.Zone;

    protected override IEnumerable<int> Scenario()
    {
        string only = Arg("part");
        var visited = new Wanted("ship of its own that can stand on one of its bridges", tries: 14);
        var parked = new Wanted("bridge the Skiff can stand on", tries: 14);
        var under = new Wanted("bridge over dry ground, too low for the Skiff to stand under", tries: 14);
        if (only is "parked" or "under") visited.Have();
        if (only is "ship" or "under") parked.Have();
        if (only is "ship" or "parked") under.Have();
        foreach (WorldChoice world in World.Rerolls().Take(1).Concat(World.EveryKind()))
        {
            if (!visited.Again && !parked.Again && !under.Again) yield break;
            World = world;
            foreach (int x in Begin()) yield return x;
            _game = Play.Game;
            Quiet(_game);
            Harness.Spare(_game, "the subject is the craft and the bridge, never the sleeper's body");
            _game.Mode = GalHack.Items.GameMode.Creative;
            foreach (int x in Harness.Noon(Zone)) yield return x;
            if (visited.Again)
            {
                SkyTraffic sky = Zone.Traffic;
                for (int i = 0; i < 7200 && !sky.Rolled; i++) yield return 0;
                var decks = sky.Ship is { } ship ? DeckSpots(Zone, ship.Vessel.Structure).Where(d => d.Over > Deep).ToList() : new();
                if (decks.Count > 0)
                {
                    visited.Have();
                    foreach (OnDeck at in HighAndLow(decks)) foreach (int x in WalkedUpTo(sky.Ship, at)) yield return x;
                }
                else visited.Lacked($"{world}{(sky.Ship == null ? ": no ship" : "")}");
            }
            if (parked.Again)
            {
                Structure skiff = _game.StarterPlan;
                // (Clear of the world's own ship, which may still stand on one of them.)
                bool Free(OnDeck d) => Zone.Traffic.Ship?.Vessel is not { } own || Zone.Planet.NearestCopy(d.Spot.At.ToGodot(), own.Body.InParentPosition.ToGodot()).DistanceTo(own.Body.InParentPosition.ToGodot()) > 100f;
                var decks = DeckSpots(Zone, skiff).Where(d => d.Over > Deep && Free(d) && Beside(d, RoughGroundSweep.Reach(skiff))).ToList();
                if (decks.Count > 0)
                {
                    parked.Have();
                    foreach (OnDeck at in HighAndLow(decks))
                    {
                        foreach (int x in BuiltOn(skiff, at)) yield return x;
                        foreach (int x in Projected(skiff, at)) yield return x;
                        foreach (int x in Pressed(skiff, at)) yield return x;
                    }
                }
                else parked.Lacked($"{world}");
            }
            if (under.Again)
            {
                Structure skiff = _game.StarterPlan;
                var spots = UnderSpots(skiff);
                if (spots.Any(s => s.In > 0))
                {
                    under.Have();
                    foreach (int x in Beneath(skiff, spots)) yield return x;
                }
                else under.Lacked($"{World}");
            }
            _game.QueueFree();
            yield return 0;
            yield return 0;
        }
    }

    /// <summary>Whether the deck goes on far enough past a craft on it for somebody to stand there and build: the piece left of a broken bridge may end right by it.</summary>
    bool Beside(OnDeck at, float reach)
    {
        var land = new LandingGround(Zone.Planet, Zone.Infra, new(), at.Spot.At, reach + 20f, 0f);
        bool On(float off) => land.DeckAt(at.Spot.At + at.Along * off) != null;
        return On(7f) && On(reach + 1.5f) && (On(reach + 3f) || On(-reach - 3f));
    }

    /// <summary>One spot on the world's highest bridges and one on its lowest, or one alone where they are much of a height.</summary>
    IEnumerable<OnDeck> HighAndLow(List<OnDeck> decks)
    {
        float high = decks.Max(d => d.Over), low = decks.Min(d => d.Over);
        var tall = decks.Where(d => d.Over > high - 1f).ToList();
        yield return tall[Rolled.Next(tall.Count)];
        if (high - low < 3f) yield break;
        var flat = decks.Where(d => d.Over < low + 1f).ToList();
        yield return flat[Rolled.Next(flat.Count)];
    }

    public readonly record struct OnDeck(SkyTraffic.LandingSpot Spot, N3 Along, float Over, RouteKind Kind);

    /// <summary>
    /// Every spot 12 m apart along the world's bridges a craft can stand on by the landing's own rule, its nose down the bridge, and how far the deck is over the ground there, m;
    /// <paramref name="quarter"/>: by a quarter turn instead, as PLACE turns it where one stands there.
    /// <paramref name="inside"/>: only where all of its hull is between the rails too, for a count of what letting it hang out over them brings.
    /// </summary>
    internal static List<OnDeck> DeckSpots(SurfaceZone z, Structure s, bool inside = false, bool quarter = false)
    {
        var planet = z.Planet;
        var stands = new Standing(s, new StructureVessel(s, z.Data.Handling).Legs, z.Data.Rules.Build.CraftGap);
        float reach = RoughGroundSweep.Reach(s), pad = s.Grid.CellSize * 0.5f;
        var found = new List<OnDeck>();
        foreach (InfraStructure bridge in planet.Infra.Structures.Where(b => b.Kind == RoadSpan.Bridge && !b.Route.Maglev))
        {
            InfraRoute r = bridge.Route;
            int mid = (bridge.First + bridge.Last) / 2;
            var c = new N3((float)r.X[mid], 0f, (float)r.Z[mid]);
            float half = (bridge.Last - bridge.First) * InfraNetwork.Spacing * 0.5f;
            var land = new LandingGround(planet, z.Infra, new(), c, half + reach + 4f, pad);
            foreach (var (at, along) in land.OnDecks(c, 0f, half + 4f))
            {
                if (land.Taken(at, reach) || land.DeckAt(at) is not { } deck) continue;
                Underfoot floor = land.FloorAt(at, reach);
                Func<float, float, float> top = !inside ? floor.Top : (x, z) => land.DeckAt(new N3(x, 0f, z)) is { } y && floor.Top(x, z) < y + 0.5f ? y : 1e6f;
                foreach (float heading in quarter ? new[] { 0f, 1f, 2f, 3f }.Select(q => q * Mathf.Pi * 0.5f) : new[] { SkyPilot.HeadingOf(along) })
                {
                    if (stands.On(floor with { Top = top }, new Basis(Vector3.Up, heading), at.X, at.Z) is not (var h, 0f)) continue;
                    found.Add(new(new(at with { Y = h }, heading, 0f, Deck: deck), along, deck - planet.Terrain.Natural(at.X, at.Z), r.Kind));
                    break;
                }
            }
        }
        return found;
    }

    /// <summary>The world's own ship brought to put down on a deck nobody is near, then walked up to.</summary>
    IEnumerable<int> WalkedUpTo(Skyship ship, OnDeck at)
    {
        Vessel v = ship.Vessel;
        Vector3 Spot() => Zone.Planet.NearestCopy(at.Spot.At.ToGodot(), _game.Survivor.WorldFeet);
        float Off() => new Vector2(Spot().X - _game.Survivor.WorldFeet.X, Spot().Z - _game.Survivor.WorldFeet.Z).Length();
        if (Off() < 700f) // STAGING: well out of the way of it
        {
            Vector3 far = Spot() + Vector3.Right * 900f;
            _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(far.X, far.Z) + Vector3.Up * 0.3f).ToNumerics());
            foreach (int x in Play.Drive.UntilSettled()) yield return x;
        }
        ship.Bring(ship.Bound ?? ship.At, at.Spot);
        int came = 0;
        for (; came < 60 * 60 * 10 && ship.Phase != SkyPhase.Landed; came++) yield return 0;
        if (ship.Phase != SkyPhase.Landed) { Fail($"SET-UP MISS: it never landed on the bridge ({ship.Phase})"); yield break; }
        ship.Stay(3600f);
        bool solid = Zone.Streamer.CollidesAt(v.Body.InParentPosition.ToGodot());
        N3 set = Local(v);
        float most = 0f;
        bool woke = false;
        void Watch()
        {
            most = MathF.Max(most, (Local(v) - set).Length());
            woke |= v.Controller is not { Frozen: true };
        }
        // Up to it along the bridge: set down where the deck is about to collide, then on foot.
        Vector3 along = at.Along.ToGodot(), start = v.Body.InParentPosition.ToGodot() + along * 45f;
        LandingGround land = Zone.Traffic.GroundRound(v.Body.InParentPosition, 60f, v);
        start.Y = (land.DeckAt(start.ToNumerics()) ?? Zone.Grounds.Natural(start.X, start.Z)) + 0.1f;
        _game.Survivor.PlaceOutside(start.ToNumerics());
        for (int i = 0; i < 1200 && (_game.Survivor.HeldAt != null || i < 60); i++) { Watch(); yield return 0; }
        float reach = RoughGroundSweep.Reach(v.Structure);
        foreach (int x in Play.Drive.WalkTo(v.Body.InParentPosition.ToGodot() + along * (reach + 2f), 1f, 40f, dig: false, hop: false)) { Watch(); yield return x; }
        for (int i = 0; i < 180; i++) { Watch(); yield return 0; }
        // (Its feet, or the lowest of its hull where that is what it stands on.)
        var stands = new Standing(v.Structure, v.Spec.Legs, v.Zone.Data.Rules.Build.CraftGap);
        var feet = stands.Legs.Select(l => Over(v, v.Body.InParentPoint(l.Hip).ToGodot()) - l.Length).ToList();
        if (feet.Count == 0) feet.Add(stands.Underside.Min(p => Over(v, v.Body.InParentPoint(p.ToNumerics()).ToGodot())));
        string what = $"set down {(solid ? "where the ground collides" : "with nobody near")} {at.Over:F1} m over the ground after {came / 60f:F0} s; walked up to {(_game.Survivor.WorldFeet - v.Body.InParentPosition.ToGodot()).Length():F0} m off it, it moved {most:F3} m at most and {(woke ? "woke" : "never woke")}; its {(stands.Legs.Count > 0 ? "feet" : "hull, which it stands on,")} {string.Join(", ", feet.Select(f => f.ToString("F2")))} m off the solid deck with its legs all the way out (under nothing: drawn in that far)";
        foreach (int x in Snap("ship", v.Body.InParentPosition.ToGodot(), along, reach, at)) yield return x;
        Check(!solid && most < Stirs && feet.Count > 0 && feet.Max() is < 0.1f and > -0.1f, $"a ship that set itself down on a bridge far from anyone still stands on it when somebody walks up: {what}");
    }

    /// <summary>Where a vessel is on the map, whichever way round it the frame has gone.</summary>
    N3 Local(Vessel v) => Zone.Planet.NearestCopy(v.Body.InParentPosition.ToGodot(), Vector3.Zero).ToNumerics();

    /// <summary>How far a point is over the first solid thing under it (the bridge's deck as it collides), m.</summary>
    float Over(Vessel craft, Vector3 p)
    {
        var hit = Zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(p + Vector3.Up * 0.2f, p + Vector3.Down * 60f, Mask.Solid.Bits, new() { craft.Binding.Collider.GetRid() }));
        return hit.Count == 0 ? float.PositiveInfinity : p.Y - hit["position"].AsVector3().Y;
    }

    /// <summary>The sleeper stood on the deck, this far down the bridge from a spot, once the deck is solid there.</summary>
    IEnumerable<int> StandOn(OnDeck at, float off)
    {
        Vector3 spot = Zone.Planet.NearestCopy(at.Spot.At.ToGodot(), _game.Survivor.WorldFeet), stand = spot + at.Along.ToGodot() * off;
        var land = new LandingGround(Zone.Planet, Zone.Infra, new(), spot.ToNumerics(), MathF.Abs(off) + 20f, 0f);
        stand.Y = (land.DeckAt(stand.ToNumerics()) ?? Zone.Grounds.Natural(stand.X, stand.Z)) + 0.1f;
        _game.Survivor.PlaceOutside(stand.ToNumerics());
        foreach (int x in Play.Drive.UntilSettled(30)) yield return x;
        foreach (int x in Play.Drive.Wait(30)) yield return x;
    }

    SkyTraffic.LandingSpot Here(OnDeck at) => at.Spot with { At = Zone.Planet.NearestCopy(at.Spot.At.ToGodot(), _game.Survivor.WorldFeet).ToNumerics() };

    /// <summary>A player's ship parked on the deck, then a block put on it by hand.</summary>
    IEnumerable<int> BuiltOn(Structure plan, OnDeck at)
    {
        float reach = RoughGroundSweep.Reach(plan);
        foreach (int x in StandOn(at, reach + 1.5f)) yield return x;
        SkyTraffic.LandingSpot spot = Here(at);
        Structure s = Blueprint.Load(Blueprint.Save(plan), plan.Catalogue, out _);
        Vessel v = Vessel.Spawn(Zone, s, spot.At, spot.Heading, landed: true); // STAGING: parked there
        foreach (int x in Play.Drive.Wait(60)) yield return x;
        float before = v.Body.InParentPosition.Y - spot.At.Y;
        foreach (int x in Snap("parked-before", spot.At.ToGodot(), at.Along.ToGodot(), reach, at)) yield return x;
        foreach (int x in Play.BlockToToolbar("steel", 5)) yield return x;
        foreach (int x in Play.Drive.Tap(Key.Tab)) yield return x;
        bool built = false;
        if (Facing(v, "steel") is var (on, face)) foreach (int x in Play.PlaceBlock(5, v, on, face, ok => built = ok)) yield return x;
        foreach (int x in Play.Drive.Wait(120)) yield return x;
        float after = v.Body.InParentPosition.Y - spot.At.Y;
        foreach (int x in Snap("parked-after", spot.At.ToGodot(), at.Along.ToGodot(), reach, at)) yield return x;
        if (!built) Fail($"SET-UP MISS: no block went on the parked ship ({_game.Builder.Verdict})");
        else Check(MathF.Abs(after) < 0.1f, $"a player's ship parked on a bridge {at.Over:F1} m over the ground stays on it when a block is built on it: {before:F2} m from where it was parked before, {after:F2} m after");
        foreach (int x in Away(v)) yield return x;
    }

    /// <summary>The nearest face of a craft the sleeper sees from where they stand that a block goes on, clear of them.</summary>
    (Int3 On, Dir Face)? Facing(Vessel v, string block)
    {
        Structure s = v.Structure;
        BlockType type = Zone.Data.Catalogue.Type(block);
        Block b = Building.Make(s, type, null, _game.Builder.Rot);
        Vector3 eye = _game.Survivor.WorldEye();
        float cell = s.Grid.CellSize;
        foreach (var (on, face, mid) in s.Cells().SelectMany(c => new[] { Dir.PosX, Dir.NegX, Dir.PosZ, Dir.NegZ, Dir.PosY }.Select(f => (c.pos, f, v.ToWorld(StructureBridge.CellCenter(s, c.pos) + f.Vec().ToVector3() * (cell * 0.49f)))))
            .OrderBy(q => q.Item3.DistanceTo(eye)).TakeWhile(q => q.Item3.DistanceTo(eye) < 6f))
        {
            if (s.Has(on + face.Vec()) || Building.Check(s, Footprint.AnchorFor(type, b.Rot, on + face.Vec(), face), b) != PlaceError.None) continue;
            Vector3 room = v.ToWorld(StructureBridge.CellCenter(s, on + face.Vec()));
            if (new Vector2(room.X - eye.X, room.Z - eye.Z).Length() < cell + 0.6f) continue;
            var hit = Zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(eye, eye + (mid - eye) * 1.05f, Mask.Solid.Bits));
            if (hit.Count > 0 && hit["position"].AsVector3().DistanceTo(mid) < 0.15f) return (on, face);
        }
        return null;
    }

    /// <summary>A blueprint the projector sets down on the deck, looked at and clicked, then built.</summary>
    IEnumerable<int> Projected(Structure plan, OnDeck at)
    {
        float reach = RoughGroundSweep.Reach(plan);
        foreach (int x in StandOn(at, 7f)) yield return x;
        SkyTraffic.LandingSpot spot = Here(at);
        Vector3 deck = spot.At.ToGodot() with { Y = spot.Deck.Value };
        float shown = float.NaN;
        void Down(Vessel made) => shown = made.Body.InParentPosition.Y;
        _game.Builder.Started += Down;
        _game.Builder.Project(plan);
        for (int i = 0; i < 300 && !_game.Builder.PlanShown; i++) foreach (int x in Play.Drive.LookAt(deck, 1)) yield return x;
        foreach (int x in Play.Drive.LookAt(deck, 6)) yield return x;
        foreach (int x in Play.Drive.Click()) yield return x;
        Vessel v = _game.Builder.Underway;
        _game.Builder.Started -= Down;
        if (v == null) { Fail($"SET-UP MISS: the projector set nothing down on the deck ({_game.Builder.Verdict})"); yield break; }
        float stood = v.Body.InParentPosition.Y;
        foreach (int x in Built(v)) yield return x;
        float left = v.Body.InParentPosition.Y - spot.Deck.Value;
        foreach (int x in Snap("projected", spot.At.ToGodot(), at.Along.ToGodot(), reach, at)) yield return x;
        Check(left > 0f && left < 6f, $"a blueprint set down on a bridge {at.Over:F1} m over the ground is built on it: shown {shown - spot.Deck.Value:F2} m over the deck, set down {stood - spot.Deck.Value:F2}, and built ({v.Structure.Count} of {plan.Count} blocks) {left:F2}");
        if (_game.Builder.Projecting) _game.Builder.StopProjecting();
        foreach (int x in Away(v)) yield return x;
    }

    /// <summary>The projector's craft built, its button held till nothing more goes on.</summary>
    IEnumerable<int> Built(Vessel v)
    {
        for (int i = 0, still = 0, count = 0; i < 3600 && still < 240 && _game.Builder.Underway == v; i++)
        {
            _game.Controls.Primary = true;
            yield return 0;
            still = v.Structure.Count > count ? 0 : still + 1;
            count = v.Structure.Count;
        }
        _game.Controls.Primary = false;
        foreach (int x in Play.Drive.Wait(60)) yield return x;
    }

    /// <summary>Creative's PLACE pressed on the deck, facing along it.</summary>
    IEnumerable<int> Pressed(Structure plan, OnDeck at)
    {
        float reach = RoughGroundSweep.Reach(plan);
        // (From whichever side of the spot they still stand on the bridge.)
        var land = new LandingGround(Zone.Planet, Zone.Infra, new(), at.Spot.At, reach + 20f, 0f);
        float side = land.DeckAt(at.Spot.At - at.Along * (reach + 3f)) != null || land.DeckAt(at.Spot.At + at.Along * (reach + 3f)) == null ? -1f : 1f;
        foreach (int x in StandOn(at, side * (reach + 3f))) yield return x;
        SkyTraffic.LandingSpot spot = Here(at);
        Play.Drive.Face(spot.At.ToGodot() with { Y = _game.Survivor.WorldEye().Y });
        foreach (int x in Play.Drive.Wait(20)) yield return x;
        WholePlacement job = _game.Builder.PlaceWhole(plan);
        for (int t = 0; t < 1800 && !job.Done; t++) yield return 0;
        foreach (int x in Play.Drive.Wait(60)) yield return x;
        // (Its deck is the one it is on: the bridge can climb or fall a metre or two on the way to it.)
        float? over = null;
        if (job.Vessel is { } made && Zone.Traffic.GroundRound(made.Body.InParentPosition, reach + 4f, made).DeckAt(made.Body.InParentPosition) is { } deck) over = made.Body.InParentPosition.Y - deck;
        string where = job.Vessel is not { } put ? $"nowhere: {job.Why}" : $"{MathX.Flat(put.Body.InParentPosition - spot.At).Length():F0} m from the spot ahead, {(over is { } o ? $"{o:F1} m over the deck there" : $"off the bridge, {put.Body.InParentPosition.Y - spot.Deck.Value:F1} m over the deck's height ahead")}";
        foreach (int x in Snap("placed", (job.Vessel?.Body.InParentPosition ?? spot.At).ToGodot(), at.Along.ToGodot(), reach, at)) yield return x;
        Check(over is > 0f and < 6f, $"PLACE pressed on a bridge {at.Over:F1} m over the ground puts the craft on it: {where}");
        if (job.Vessel != null) foreach (int x in Away(job.Vessel)) yield return x;
    }

    /// <summary>
    /// Dry ground under the middle of a bridge that a craft fits, turned as PLACE turns one for somebody facing across it (<c>Look</c>): where its origin stands there, and how
    /// many of its blocks would be in the deck over it (0: it stands well clear under it).
    /// </summary>
    List<(Vector3 At, float Look, float Room, int In)> UnderSpots(Structure plan)
    {
        var planet = Zone.Planet;
        var stands = new Standing(plan, new StructureVessel(plan, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);
        float reach = RoughGroundSweep.Reach(plan);
        Func<float, float, float> top = (x, z) => planet.Terrain.Natural(x, z);
        var ground = new Underfoot(top, top, top, null, false);
        var found = new List<(Vector3, float, float, int)>();
        foreach (InfraStructure bridge in planet.Infra.Structures.Where(b => b.Kind == RoadSpan.Bridge && !b.Route.Maglev))
        {
            int mid = (bridge.First + bridge.Last) / 2;
            var c = new N3((float)bridge.Route.X[mid], 0f, (float)bridge.Route.Z[mid]);
            float half = (bridge.Last - bridge.First) * InfraNetwork.Spacing * 0.5f;
            var land = new LandingGround(planet, Zone.Infra, new(), c, half + reach + 4f, 0f);
            foreach (var (at, along) in land.OnDecks(c, 0f, half + 4f))
            {
                float look = SkyPilot.HeadingOf(new N3(along.Z, 0f, -along.X)), turn = MathF.Round(look / (Mathf.Pi * 0.5f)) * Mathf.Pi * 0.5f;
                if (Enumerable.Range(0, 9).Any(k => Zone.Water != null && Zone.Water.LiquidAt(at.X + (k % 3 - 1) * reach, at.Z + (k / 3 - 1) * reach, out _))) continue;
                Vector3 from = Before(at.ToGodot(), look, reach);
                if (land.DeckAt(from.ToNumerics()) != null || planet.Terrain.Natural(at.X, at.Z) is var under && MathF.Abs(planet.Terrain.Natural(from.X, from.Z) - under) > 1.5f) continue;
                if (stands.On(ground, new Basis(Vector3.Up, turn), at.X, at.Z) is not (var y, 0f)) continue;
                var frame = new Transform3D(new Basis(Vector3.Up, turn), at.ToGodot() with { Y = y });
                float room = Room(plan, frame, land);
                if (room is < 0f or > 0.5f) found.Add((frame.Origin, look, room, InDeck(plan, frame, land)));
            }
        }
        return found;
    }

    /// <summary>Where somebody stands for a spot to be the first PLACE looks at ahead of them.</summary>
    static Vector3 Before(Vector3 spot, float look, float reach) => spot - new Basis(Vector3.Up, look) * Vector3.Forward * (reach - 1.5f + 3f);

    /// <summary>The least room over a craft's blocks to the underside of the thickest deck over them, m; and how many of its blocks are in a deck (the top half metre of it).</summary>
    static float Room(Structure s, Transform3D frame, LandingGround land) => s.Cells().Select(c => frame * (c.pos.ToVector3().ToGodot() * s.Grid.CellSize)).Min(p => land.DeckAt(p.ToNumerics()) is { } d ? d - 1.1f - p.Y - s.Grid.CellSize * 0.5f : 99f);

    static int InDeck(Structure s, Transform3D frame, LandingGround land) => s.Cells().Select(c => frame * (c.pos.ToVector3().ToGodot() * s.Grid.CellSize)).Count(p => land.DeckAt(p.ToNumerics()) is { } d && p.Y + s.Grid.CellSize * 0.5f > d - 0.4f && p.Y - s.Grid.CellSize * 0.5f < d);

    /// <summary>
    /// PLACE pressed and the projector clicked at the ground under a bridge too low for a craft, which it would stand on but for the deck; and, on a world with one, under a bridge
    /// high enough: none is set down with a block in the deck.
    /// </summary>
    IEnumerable<int> Beneath(Structure plan, List<(Vector3 At, float Look, float Room, int In)> spots)
    {
        float reach = RoughGroundSweep.Reach(plan);
        var low = spots.Where(s => s.In > 0).ToList();
        var high = spots.Where(s => s.Room is > 0.5f and < 90f).ToList();
        var through = new List<string>();
        var said = new List<string>();
        foreach (var (spot, tooLow) in low.OrderBy(_ => Rolled.Next()).Take(1).Select(s => (s, true)).Concat(high.OrderBy(_ => Rolled.Next()).Take(1).Select(s => (s, false))))
        {
            Vector3 Mine() => Zone.Planet.NearestCopy(spot.At, _game.Survivor.WorldFeet);
            string name = tooLow ? $"a low bridge ({spot.In} blocks of it would be in the deck)" : $"a high one ({spot.Room:F1} m to spare)";
            foreach (bool projector in new[] { false, true })
            {
                Vector3 stand = Before(Mine(), spot.Look, projector ? 5.5f : reach);
                _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(stand.X, stand.Z) + Vector3.Up * 0.1f).ToNumerics());
                foreach (int x in Play.Drive.UntilSettled(30)) yield return x;
                foreach (int x in Play.Drive.Wait(30)) yield return x;
                Vessel v;
                string why;
                float shown = float.NaN;
                void Begun(Vessel made) => shown = made.Body.InParentPosition.Y;
                if (projector)
                {
                    Vector3 foot = Mine() with { Y = Zone.Grounds.Natural(spot.At.X, spot.At.Z) };
                    _game.Builder.Project(plan);
                    for (int i = 0; i < 300 && !_game.Builder.PlanShown; i++) foreach (int x in Play.Drive.LookAt(foot, 1)) yield return x;
                    foreach (int x in Play.Drive.LookAt(foot, 6)) yield return x;
                    if (!_game.Builder.PlanShown) Fail($"SET-UP MISS: the projector's ghost never showed on the ground under {name} ({_game.Builder.Verdict})");
                    why = _game.Builder.Verdict;
                    _game.Builder.Started += Begun;
                    foreach (int x in Play.Drive.Click()) yield return x;
                    _game.Builder.Started -= Begun;
                    v = _game.Builder.Underway;
                    if (v != null) foreach (int x in Built(v)) yield return x;
                }
                else
                {
                    Play.Drive.Face(_game.Survivor.WorldEye() + new Basis(Vector3.Up, spot.Look) * Vector3.Forward * 10f);
                    foreach (int x in Play.Drive.Wait(20)) yield return x;
                    WholePlacement job = _game.Builder.PlaceWhole(plan);
                    for (int t = 0; t < 1800 && !job.Done; t++) yield return 0;
                    (v, why) = (job.Vessel, job.Why);
                }
                foreach (int x in Play.Drive.Wait(30)) yield return x;
                string how = projector ? "the projector" : "PLACE";
                if (v == null) said.Add($"{how} under {name}: nothing set down, {why}");
                else
                {
                    var at = new Transform3D(v.Body.InParentRotation.ToBasis(), v.Body.InParentPosition.ToGodot());
                    LandingGround land = Zone.Traffic.GroundRound(v.Body.InParentPosition, reach + 10f, v);
                    int within = InDeck(v.Structure, at, land);
                    string line = $"{how} under {name}: set down {(v.Body.InParentPosition.ToGodot() - Mine()).Length():F0} m from the spot under it, {within} blocks in the deck{(projector ? $", {v.Body.InParentPosition.Y - shown:F1} m over where it was shown" : "")}";
                    said.Add(line);
                    if (within > 0 || projector && MathF.Abs(v.Body.InParentPosition.Y - shown) > 1.5f) through.Add(line); // (shown under the deck and ended up on it)
                }
                Vector3 along = new Basis(Vector3.Up, spot.Look) * Vector3.Right;
                foreach (int x in Snap($"{(tooLow ? "low" : "high")}-under-{(projector ? "projector" : "place")}", Mine(), along, reach, new(new(spot.At.ToNumerics(), 0f, Deck: spot.At.Y + 3f), along.ToNumerics(), 0f, default))) yield return x;
                if (_game.Builder.Projecting) _game.Builder.StopProjecting();
                if (v != null) foreach (int x in Away(v)) yield return x;
            }
        }
        GD.Print($"  ({string.Join("; ", said)})");
        Check(low.Count > 0 && through.Count == 0, $"no craft is set down under a bridge with a block of it in the deck, or shown under one and set down on it: {string.Join("; ", said)}");
    }

    IEnumerable<int> Away(Vessel v)
    {
        Zone.Remove(v);
        foreach (int x in Play.Drive.Wait(10)) yield return x;
    }

    /// <summary>--shots=folder, in a window: a spot on a bridge from off its side and from down the deck.</summary>
    IEnumerable<int> Snap(string name, Vector3 at, Vector3 along, float reach, OnDeck on)
    {
        if (Arg("shots") is not { } dir || DisplayServer.GetName() == "headless") yield break;
        System.IO.Directory.CreateDirectory(dir);
        foreach (int x in Harness.Noon(Zone)) yield return x;
        Vector3 side = along.Cross(Vector3.Up).Normalized();
        // (From the first of a few places with nothing between it and the craft.)
        bool Sees(Vector3 eye) => Zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(eye, at + (eye - at).Normalized() * reach, Mask.Solid.Bits)).Count == 0;
        Vector3 From(params Vector3[] eyes) => eyes.Where(e => Sees(e) && Zone.GetWorld3D().DirectSpaceState.IntersectPoint(new() { Position = e, CollisionMask = Mask.Solid.Bits }).Count == 0).Concat(eyes).First();
        // (From off its side, 25 m from it, the deck's edge across the middle of the picture.)
        Vector3 off = side * 25f, down = along * 25f, up = Vector3.Up, deck = at with { Y = on.Spot.Deck.Value };
        foreach (var (view, eye) in new[] { ("side", From(deck + off + up * 2f, deck - off + up * 2f, deck + off + along * 10f + up * 5f, deck - off + along * 10f + up * 5f, deck + off - along * 10f + up * 5f, deck - off - along * 10f + up * 5f)), ("deck", From(deck + down + up * 3f + side * 2f, deck - down + up * 3f + side * 2f, deck + down * 0.7f + up * 4f)) })
        {
            _game.Visor.Visible = false;
            _game.FixedCamera = new Transform3D(Basis.LookingAt((deck - eye).Normalized(), Vector3.Up), eye);
            foreach (int x in Play.Drive.Wait(40)) yield return x;
            string file = $"{dir}/{World.Kind}-{name}-{on.Over:F0}m-{view}.png";
            GD.Print(GetViewport().GetTexture().GetImage().SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
        }
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
