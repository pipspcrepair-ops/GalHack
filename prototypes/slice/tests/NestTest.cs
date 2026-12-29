using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Terrain;
using Slice.Game;
using Slice.Items;
using Slice.Orbit;
using Slice.Player;
using Slice.Surface;
using Slice.Ui;
using Slice.Vessels;
using Slice.Worlds;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Right at any depth (T2.7 slice 2, piece 1; ARCHITECTURE.md section 2, "Cabins nest to any depth"): a craft with two sleepers in it stands
/// in a base's hall, and is the base's by that (piece 3), 30 m over the ground so the ground is no part of it.
/// What the game reads of the sleepers, of a bag and of a constructor two deep is held against where they really are, worked out here from the engine's own
/// nodes: their place, turn and speed in the world, what marks them, the gravity they feel, what a look out meets and what one in does. Then a
/// piece is cut off the craft, and the whole nest is taken out of its world and put back. Before that, of sleepers in the base
/// with the craft standing by them: the way a blow throws, the craft's ladder, the ground asked for ahead of one on
/// foot in a craft that flies, and two aboard the craft as it goes out of the world without the base.
///
/// Run: tools/test.ps1 -Project prototypes/slice -Scene res://tests/NestTest.tscn (-Extra '--type=meadow', or '--start=moon', '--start=orbit')
/// </summary>
public partial class NestTest : FocusScene
{
    protected override double WatchdogMinutes => 14;

    /// <summary>What is read may be this far off what is, m (m/s, m/s²): a float's worth at a map's far side.</summary>
    const float Near = 0.05f;

    Game.Game _game;
    SurfaceZone _zone;
    Vessel _deck, _craft;
    Sleeper _a, _b;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        _zone = _game.Zone;
        Quiet(_game);
        Harness.Spare(_game, "a scene of places and frames, up in the air");

        // STAGING: a base's hall 25 m square and 9 m high, one side of it open, turned, fixed 30 m over the ground (60 m off, in space).
        Catalogue cat = _zone.Data.Catalogue;
        Vector3 by = _game.Survivor.WorldFeet, site = _zone is OrbitZone ? by + new Vector3(0f, 60f, 60f) : _zone.Grounds.NaturalAt(by.X + 45f, by.Z) + Vector3.Up * 30f;
        var plan = new Structure(cat) { Name = "Deck", Mode = CoreMode.Base };
        void Set(Structure s, int x, int y, int z) => s.Set(new Int3(x, y, z), Building.Make(s, cat.Type("iron-plated")));
        for (int x = -12; x <= 12; x++)
        {
            for (int z = -12; z <= 12; z++)
            {
                Set(plan, x, 0, z);
                Set(plan, x, 10, z);
            }
            for (int y = 1; y <= 9; y++) Set(plan, x, y, -12);
        }
        for (int z = -11; z <= 11; z++)
            for (int y = 1; y <= 9; y++)
            {
                Set(plan, -12, y, z);
                Set(plan, 12, y, z);
            }
        plan.SetCore(new Int3(12, 1, 12), Building.Make(plan, cat.CoreType), Claim.Sleepers);
        plan.DirtyChunks.Clear();
        float heading = 0.4f + (float)Rolled.NextDouble() * 0.6f, turned = 0.3f + (float)Rolled.NextDouble() * 0.3f;
        _deck = Vessel.SpawnBase(_zone, plan, site.ToNumerics(), heading);

        // And a craft: one room 5 m across, its front open, a mast on its roof held by one block, a ladder up its side.
        var hull = new Structure(cat) { Name = "Nested craft" };
        for (int x = -3; x <= 3; x++)
            for (int z = -3; z <= 3; z++)
                for (int y = 0; y <= 4; y++)
                    if (y is 0 or 4 || Math.Abs(x) == 3 || z == 3) Set(hull, x, y, z);
        for (int y = 5; y <= 7; y++) Set(hull, 0, y, 0);
        Set(hull, 1, 7, 0);
        if (!Orientations.TryParse("+y-x", out int sideways)) throw new InvalidOperationException("no such way to face"); // (its back, by which it is mounted, to the wall)
        for (int y = 0; y <= 4; y++) hull.Set(new Int3(-4, y, 0), Building.Make(hull, cat.Type("ladder"), null, sideways));
        hull.SetCore(new Int3(2, 1, 2), Building.Make(hull, cat.CoreType), Claim.Sleepers);
        hull.DirtyChunks.Clear();
        float cell = hull.Grid.CellSize, floor = cell * 0.5f;
        N.Vector3 stands = new(0f, cell + 0.02f, 0f); // its floor on the deck's
        _craft = Vessel.Spawn(_zone, hull, _deck.Body.InParentPoint(stands), heading + turned, landed: true);
        foreach (int x in Play.Drive.Wait(5)) yield return x;

        _a = _game.Local;
        foreach (int x in Play.Drive.Harness.AddSleeper(Play.Drive.Harness.Here(), by + new Vector3(4f, 0f, 3f), s => _b = s)) yield return x;
        Harness.Spare(_game, "the second sleeper too");

        foreach (int x in OneDeep(floor)) yield return x;
        _a.Body.PlaceOutside(by.ToNumerics());

        // The second sleeper aboard it, the first outside.
        _b.Body.PlaceAboard(_craft, new N.Vector3(1.5f, floor + 0.05f, 0.5f));
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        if (_craft.Body.Frame != _deck.Body || _craft.Node.GetParent() != _deck.Cabin || _b.Body.Body.Frame != _craft.Body || _b.Body.Node.GetParent() != _craft.Cabin || Of(_craft).Origin.DistanceTo(Of(_deck) * stands.ToGodot()) > 0.3f)
        {
            Fail($"set-up: the craft in the deck's cabin and the second sleeper in the craft's (the craft in {_craft.Body.Frame?.Label ?? "the world"}, {Of(_craft).Origin.DistanceTo(Of(_deck) * stands.ToGodot()):F2} m from its stand; they in {_b.Body.Body.Frame?.Label ?? "the world"})");
            yield break;
        }

        // From outside: the visor's marker of a craft that stands in another's cabin.
        Vector3 core = Of(_craft) * StructureBridge.CellCenter(hull, hull.Core.Value).ToGodot();
        Marked("the visor marks a craft in a base's cabin at its core", "vessel", core);

        _a.Body.PlaceAboard(_craft, new N.Vector3(0f, floor + 0.05f, 0f));
        (_a.Body.Yaw, _a.Body.Pitch) = (0f, 0f);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        if (_a.Body.Body.Frame != _craft.Body || _b.Body.Body.Frame != _craft.Body)
        {
            Fail($"set-up: both sleepers in the craft's cabin (they are in {_a.Body.Body.Frame?.Label ?? "the world"} and {_b.Body.Body.Frame?.Label ?? "the world"})");
            yield break;
        }

        Places();
        Speeds();
        Pulls();
        Looks();
        foreach (int x in Cargo(floor)) yield return x;
        foreach (int x in Cut()) yield return x;
        foreach (int x in OutAndBack("a base with a craft in it with two sleepers in it", _deck, _craft)) yield return x;
        Harness.Gathered(_game);

        // A bag an arm's length off the craft's open side, and a sleeper aboard at that edge: it stands in the craft's cabin for them.
        Lootable outside = _zone.Loot.Kept(Bill.Of(("stone", 5)), Of(_craft) * new Vector3(0f, floor, -4f), Claim.Sleepers, _a, _game.Worlds.Made(_zone));
        outside.HeldBy = _deck;
        outside.At = Of(_deck).AffineInverse() * new Transform3D(Basis.Identity, Of(_craft) * new Vector3(0f, floor, -4f));
        _zone.Put(outside);
        _a.Body.PlaceAboard(_craft, new N.Vector3(0f, floor + 0.05f, -3f));
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        Twins twins = _zone.Host.Twins;
        int stood = twins.Standing;
        if (stood == 0) Fail($"set-up: nothing stands by the sleepers in the craft for the bag outside it ({Far(_a.Body.WorldFeet.DistanceTo(Of(_craft) * new Vector3(0f, floor, -4f)))} from them)");
        _game.QueueFree();
        yield return 0;
        Check(twins.Standing == 0, $"what stood by the sleepers for what is outside their cabin goes with the game, before the spaces it stood in ({stood} before, {twins.Standing} after)");
    }

    // ---- What is so: from the engine's own nodes, each in the space of what holds it ----------------------------------------------

    Transform3D Of(Vessel v) => Of(v.Node);
    Transform3D Of(Survivor s) => Of(s.Node);

    Transform3D Of(Node3D n) => n.GetParent() == _deck.Cabin ? _deck.Node.GlobalTransform * n.Transform : n.GetParent() == _craft.Cabin ? Of(_craft.Node) * n.Transform : n.GlobalTransform;

    // ---- One deep ------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Aboard one structure and by another: a blow in the base, the craft's ladder climbed from the base's cabin, one on foot in the
    /// craft as it flies, and the craft taken out of its world and back with both sleepers in it, and without the base.
    /// </summary>
    IEnumerable<int> OneDeep(float floor)
    {
        Survivor first = _a.Body, second = _b.Body;
        float cell = _deck.Structure.Grid.CellSize;
        first.PlaceAboard(_deck, new N.Vector3(5f, floor + 0.05f, 7f));
        second.PlaceAboard(_deck, new N.Vector3(8f, floor + 0.05f, 4f));
        foreach (int x in Play.Drive.Wait(10)) yield return x;
        if (first.Body.Frame != _deck.Body || second.Body.Frame != _deck.Body)
        {
            Fail($"set-up: both sleepers in the base's cabin (they are in {first.Body.Frame?.Label ?? "the world"} and {second.Body.Frame?.Label ?? "the world"})");
            yield break;
        }

        var push = new Vector3(0f, 0f, 5f);
        N.Vector3 was = second.Body.InParentVelocity;
        second.Knock(push);
        Vector3 thrown = Of(_deck).Basis * (second.Body.InParentVelocity - was).ToGodot();
        second.Body.InParentVelocity = was; // (read at once: nothing steps)
        float off = Mathf.RadToDeg((thrown with { Y = 0f }).AngleTo(push));
        Check(off < 0.5f, $"a blow throws a sleeper in a base's cabin the way it goes in the world ({off:F1}° off it)");

        // The craft's ladder: from its foot, W, looking at the wall it is on, a metre and a half up.
        first.PlaceAboard(_deck, (Of(_deck).AffineInverse() * (Of(_craft) * new Vector3(-4f * cell, 0.05f - floor, 0f))).ToNumerics());
        foreach (int x in Play.Drive.Wait(2)) yield return x;
        float risen = 0f, aside = 0f, foot = (Of(_craft).AffineInverse() * Of(first).Origin).Y;
        for (int i = 0; i < 240 && risen < 1.5f; i++)
        {
            Play.Drive.Face(first.WorldEye() + Of(_craft).Basis.X * 4f);
            _game.Controls.Hold(Key.W, true);
            yield return 0;
            Vector3 at = Of(_craft).AffineInverse() * Of(first).Origin;
            risen = at.Y - foot;
            aside = MathF.Max(aside, new Vector2(at.X + 4f * cell, at.Z).Length());
        }
        _game.Controls.Hold(Key.W, false);
        Check(risen >= 1.5f && aside < 0.5f * cell && first.Body.Frame == _craft.Body,
            $"a sleeper in a base's cabin climbs the ladder of a craft standing in the base, up its own line, the craft's while they hang on it ({risen:F2} m up it, {Far(aside)} off its line at most, in {first.Body.Frame?.Label ?? "the world"})");

        // On foot in the craft as it flies (its speed set by hand and read at once: nothing steps).
        first.PlaceAboard(_craft, new N.Vector3(0f, floor + 0.05f, 0f));
        second.PlaceAboard(_craft, new N.Vector3(1.5f, floor + 0.05f, 0.5f));
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        Body craft = _craft.Body;
        (N.Vector3, N.Vector3) wasCraft = (craft.InParentVelocity, craft.InParentAngularVelocity);
        was = second.Body.InParentVelocity;
        (craft.InParentVelocity, craft.InParentAngularVelocity) = (new(40f, 2f, -12f), new(0f, 0.2f, 0f));
        second.Body.InParentVelocity = new(1f, 0f, -1.5f);
        Transform3D c = Of(_craft);
        Vector3 stands = Of(second).Origin, going = Of(_deck).Basis * craft.InParentVelocity.ToGodot() + (Of(_deck).Basis * craft.InParentAngularVelocity.ToGodot()).Cross(stands - c.Origin) + c.Basis * second.Body.InParentVelocity.ToGodot();
        TerrainStreamer.Interest point = _game.Worlds.PointsOn(_zone).MinBy(p => p.At.DistanceTo(stands));
        (craft.InParentVelocity, craft.InParentAngularVelocity) = wasCraft;
        second.Body.InParentVelocity = was;
        Vector3 ahead = stands + (going with { Y = 0f }) * TerrainStreamer.Interest.LookAhead;
        Check(point.Ahead.DistanceTo(ahead) < 0.1f, $"the ground is asked for where a sleeper on foot in a flying craft will be ({stands.DistanceTo(point.Ahead):F1} m ahead of them, {stands.DistanceTo(ahead):F1} m so, {Far(point.Ahead.DistanceTo(ahead))} apart)");

        foreach (int x in OutAndBack("a craft with two sleepers in it", _craft)) yield return x;
    }

    // ---- Two deep ------------------------------------------------------------------------------------------------------------------

    /// <summary>A sleeper two deep: where they are, how they are turned, and where their eye is and looks.</summary>
    void Places()
    {
        var off = new List<string>();
        float place = 0f, turn = 0f, eye = 0f, aim = 0f;
        foreach (Survivor s in new[] { _a.Body, _b.Body })
        {
            Transform3D at = Of(s);
            place = MathF.Max(place, s.WorldFeet.DistanceTo(at.Origin));
            turn = MathF.Max(turn, s.Body.WorldRotation.ToBasis().GetRotationQuaternion().AngleTo(at.Basis.GetRotationQuaternion()));
            eye = MathF.Max(eye, s.WorldEye().DistanceTo(at.Origin + at.Basis.Y * s.EyeAbove));
            aim = MathF.Max(aim, s.WorldLook().AngleTo(at.Basis * new Basis(Vector3.Up, s.Yaw) * new Basis(Vector3.Right, s.Pitch) * Vector3.Forward));
        }
        Check(place < Near && turn < 0.002f, $"a sleeper in a craft in a base's cabin is where they stand in the world, turned as they are ({Far(place)} off, {Mathf.RadToDeg(turn):F1}° round)");
        Check(eye < Near && aim < 0.002f, $"their eye is where it is in the world, and looks where it looks ({Far(eye)} off, {Mathf.RadToDeg(aim):F1}°)");
    }

    /// <summary>Their speed in the world, with the base, the craft and they all going and turning (set by hand and read at once: nothing steps).</summary>
    void Speeds()
    {
        Body deck = _deck.Body, craft = _craft.Body, body = _b.Body.Body;
        (N.Vector3, N.Vector3) wasDeck = (deck.InParentVelocity, deck.InParentAngularVelocity), wasCraft = (craft.InParentVelocity, craft.InParentAngularVelocity);
        N.Vector3 was = body.InParentVelocity;
        (deck.InParentVelocity, deck.InParentAngularVelocity) = (new(20f, 3f, -7f), new(0f, 0.3f, 0.05f));
        (craft.InParentVelocity, craft.InParentAngularVelocity) = (new(-2f, 0.5f, 4f), new(0.1f, -0.4f, 0f));
        body.InParentVelocity = new(1f, 0f, -1.5f);
        Transform3D d = Of(_deck), c = _craft.Node.Transform, s = _b.Body.Node.Transform;
        Vector3 inCraft = c.Basis * s.Origin, inDeck = d.Basis * (c.Origin + inCraft);
        Vector3 going = deck.InParentVelocity.ToGodot() + deck.InParentAngularVelocity.ToGodot().Cross(inDeck)
            + d.Basis * (craft.InParentVelocity.ToGodot() + craft.InParentAngularVelocity.ToGodot().Cross(inCraft) + c.Basis * body.InParentVelocity.ToGodot());
        Vector3 read = body.WorldVelocity.ToGodot();
        (deck.InParentVelocity, deck.InParentAngularVelocity) = wasDeck;
        (craft.InParentVelocity, craft.InParentAngularVelocity) = wasCraft;
        body.InParentVelocity = was;
        Check(read.DistanceTo(going) < Near, $"a sleeper in a craft in a base's cabin goes in the world as all three go together ({read.Length():F1} m/s read, {going.Length():F1} so, {read.DistanceTo(going):F2} m/s apart)");
    }

    /// <summary>
    /// The gravity they feel, the base leaning over so each has its own way down: the craft's own with its core on, the base's with that off,
    /// and with both off the world's.
    /// </summary>
    void Pulls()
    {
        Body deck = _deck.Body, craft = _craft.Body, body = _b.Body.Body;
        bool deckOn = deck.Core.On, craftOn = craft.Core.On;
        N.Quaternion deckAt = deck.InParentRotation;
        // Leaned by its node and its body alike, for as long as it takes to read.
        deck.InParentRotation = N.Quaternion.Normalize(deckAt * N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitZ, 0.5f));
        _deck.Binding.Teleport();
        (Vector3 Felt, Vector3 So) Read(bool craftsOn, bool basesOn, Func<Vector3> so)
        {
            (craft.Core.On, deck.Core.On) = (craftsOn, basesOn);
            return (Of(_b.Body).Basis * _zone.Physics.GravityAt(body).ToGodot(), so());
        }
        var own = Read(true, true, () => Of(_craft).Basis * craft.Core.Local.ToGodot());
        var bases = Read(false, true, () => Of(_deck).Basis * deck.Core.Local.ToGodot());
        var worlds = Read(false, false, () => _zone.Physics.Zone.At(Of(_b.Body).Origin.ToNumerics()).ToGodot());
        deck.InParentRotation = deckAt;
        _deck.Binding.Teleport();
        (deck.Core.On, craft.Core.On) = (deckOn, craftOn);

        static float Off((Vector3 Felt, Vector3 So) g) => g.Felt.DistanceTo(g.So);
        static string Said((Vector3 Felt, Vector3 So) g) => $"{g.Felt.Length():F2} m/s² of {g.So.Length():F2}, {Off(g):F2} off";
        Check(Off(own) < Near && Off(bases) < Near, $"a sleeper in a craft in a base's cabin is under the craft's own gravity, and under the base's with the craft's core off ({Said(own)}; {Said(bases)}; the base leaning 29°)");
        Check(Off(worlds) < Near, $"with both cores off they are under the world's gravity, the way it pulls, or none in space ({Said(worlds)}; the base leaning 29°)");
    }

    /// <summary>A look out of the craft's open front meets the base's wall; one from outside at the craft meets the craft.</summary>
    void Looks()
    {
        Transform3D deck = Of(_deck), craft = Of(_craft);
        float half = _deck.Structure.Grid.CellSize * 0.5f;
        bool met = _zone.Look(_a.Body, 60f, Mask.Solid, out LookHit hit);
        Vector3 on = deck.AffineInverse() * hit.Point;
        Transform3D eye = new(Of(_a.Body).Basis, Of(_a.Body).Origin + Of(_a.Body).Basis.Y * _a.Body.EyeAbove);
        Vector3 from = deck.AffineInverse() * eye.Origin, along = deck.Basis.Inverse() * (eye.Basis * new Basis(Vector3.Up, _a.Body.Yaw) * Vector3.Forward);
        Vector3 due = from + along * ((-12f + half) * _deck.Structure.Grid.CellSize - from.Z) / along.Z;
        Check(met && hit.Vessel == _deck && on.DistanceTo(due) < 0.1f && hit.Cell.Z == -12,
            $"a look out of a craft in a base's cabin meets the base's wall ({(met ? $"it met {hit.Vessel?.Name ?? "no structure"} at {hit.Distance:F1} m, cell {hit.Cell}" : "it met nothing")}; the wall is {from.DistanceTo(due):F1} m off)");

        Vector3 outside = deck * new Vector3(9f, 3.5f, 8f), at = craft * new Vector3(3f, 2f, 1f);
        met = _zone.Look(outside, (at - outside).Normalized(), 60f, Mask.Solid, out hit);
        Vector3 face = craft.AffineInverse() * hit.Point;
        float skin = MathF.Min(MathF.Abs(MathF.Abs(face.X) - 3.5f), MathF.Abs(MathF.Abs(face.Z) - 3.5f));
        Check(met && hit.Vessel == _craft && skin < 0.05f && _craft.Structure.Has(hit.Cell),
            $"a look from outside at a craft in a base's cabin meets the craft ({(met ? $"it met {hit.Vessel?.Name ?? "no structure"} at {hit.Distance:F1} m, cell {hit.Cell}" : "it met nothing")}; the craft is {outside.DistanceTo(at):F1} m off)");
    }

    /// <summary>A bag of theirs and a constructor held by the base, then by the craft: the bag's marker, their marks on the map, and their places in the ledger.</summary>
    IEnumerable<int> Cargo(float floor)
    {
        Vector3 bagAt = Of(_deck) * new Vector3(6f, floor, 6f), fabAt = Of(_deck) * new Vector3(-6f, floor, 6f);
        Lootable bag = _zone.Loot.Kept(Bill.Of(("stone", 5)), bagAt, Claim.Sleepers, _a, _game.Worlds.Made(_zone));
        MachineDef machine = _zone.Data.Items.Machines.All.First(m => m.ItemId == "survival-constructor");
        Device fab = Device.Place(_zone, machine, machine.ItemId, fabAt, 0.3f, Claim.Sleepers);
        foreach ((Vessel holder, string where) in new[] { (_deck, "in a base's cabin"), (_craft, "in a craft in a base's cabin") })
        {
            // Into its holder's cabin, by hand: the same thing to the engine whatever the game reads of it.
            Transform3D into = Of(holder).AffineInverse();
            Vector3 spot = holder == _craft ? Of(_craft) * new Vector3(-1.5f, floor, 1f) : bagAt, stand = holder == _craft ? Of(_craft) * new Vector3(-1f, floor, -1.5f) : fabAt;
            foreach ((IPlaced thing, Vector3 to) in new (IPlaced, Vector3)[] { (bag, spot), (fab, stand) })
            {
                thing.HeldBy = holder;
                thing.At = into * new Transform3D(Basis.Identity, to);
                _zone.Put(thing);
            }
            foreach (int x in Play.Drive.Wait(5)) yield return x;
            Marked($"the visor marks a bag {where} where it lies", "bag", spot);

            _game.Menu.OpenMap(MapLevel.Local);
            foreach (int x in Play.Drive.Wait(15)) yield return x;
            var shown = _game.Menu.Root.Map.Levels.NearThingsShown.ToList();
            foreach (int x in Play.CloseMenu()) yield return x;
            float Off(object thing, Vector3 at) => shown.Where(m => m.Thing == thing).Select(m => m.At.DistanceTo(at)).DefaultIfEmpty(float.PositiveInfinity).Max();
            Check(Off(bag, spot) < Near && Off(fab, stand) < Near, $"the map marks a bag and a constructor {where} where they are (the bag {Far(Off(bag, spot))} off, the constructor {Far(Off(fab, stand))})");

            float bagKept = Kept(bag).DistanceTo(spot), fabKept = Kept(fab).DistanceTo(stand);
            Check(bagKept < Near && fabKept < Near, $"the ledger's place for a bag and a constructor {where} is where they are (the bag {Far(bagKept)} off, the constructor {Far(fabKept)})");
        }
    }

    /// <summary>A thing's place as its record would keep it, in the world.</summary>
    Vector3 Kept(object thing)
    {
        float[] at = WorldManager.PlacingOf(thing, _zone).At;
        var place = new N.Vector3(at[0], at[1], at[2]);
        return (_zone is OrbitZone o ? o.Home.ToWorld(place) : place).ToGodot();
    }

    /// <summary>The one marker of a kind the visor has for it, and how far from where it should be.</summary>
    void Marked(string what, string kind, Vector3 at)
    {
        List<Visor.Marker> marks = _game.Visor.Markers().Where(m => m.Kind == kind && (kind != "vessel" || m.Tag == _craft.Name.ToUpperInvariant())).ToList();
        float off = marks.Count == 0 ? float.PositiveInfinity : marks.Max(m => m.At.DistanceTo(at));
        Check(marks.Count == 1 && off < Near, $"{what} ({marks.Count} marker(s), {Far(off)} off)");
    }

    /// <summary>The block that holds the craft's mast is taken out: the mast comes off in the space the craft is in, and lies by it.</summary>
    IEnumerable<int> Cut()
    {
        Transform3D craft = Of(_craft);
        RemoveResult r = Building.Remove(_craft.Structure, new Int3(0, 5, 0), null);
        if (r.Status != RemoveStatus.Removed || r.Wrecks.Count != 1)
        {
            Fail($"set-up: the craft's mast cut loose ({r.Status}, {r.Wrecks?.Count} piece(s))");
            yield break;
        }
        Vessel piece = _craft.Sever(r.Wrecks[0]);
        _craft.ApplyEdits();
        bool there = piece.Body.Frame == _deck.Body && piece.Node.GetParent() == _deck.Cabin;
        float off = (there ? Of(piece) : piece.Node.GlobalTransform).Origin.DistanceTo(craft.Origin), read = piece.Body.WorldPosition.ToGodot().DistanceTo(craft.Origin);
        Check(there && off < Near && read < Near, $"a piece cut off a craft in a base's cabin is in the base's cabin, where it was (it is in {piece.Body.Frame?.Label ?? "the world"}, {Far(off)} from where it was, {Far(read)} as read)");
        foreach (int x in Play.Drive.Wait(90)) yield return x;
        // (Its middle, by its own node: the piece keeps the craft's origin, which goes under the deck as the piece turns over.)
        Vector3 lies = there ? Of(_deck).AffineInverse() * (Of(piece) * piece.Body.CenterOfMass.ToGodot()) : Vector3.Inf;
        Check(_zone.Vessels.Contains(piece) && lies.Length() < 20f && lies.Y > 0f, $"it falls on what it was cut from or on the base's deck, not out of the world ({(lies.IsFinite() ? $"its middle {lies.Length():F1} m from the deck's, {lies.Y:F1} m over it" : "not in the base's cabin")})");
    }

    /// <summary>
    /// A structure with all that is in it out of its world by its handles and back into it, as a crossing takes it, both sleepers in the last
    /// of <paramref name="hulls"/> (each in the one before it): everyone with their body, their binding and what they are in.
    /// </summary>
    IEnumerable<int> OutAndBack(string what, params Vessel[] hulls)
    {
        var all = hulls.Select(v => (Name: v == _deck ? "the base" : "the craft", v.Body, v.Binding)).ToList();
        all.Add(("the first sleeper", _a.Body.Body, _a.Body.Binding));
        all.Add(("the second sleeper", _b.Body.Body, _b.Body.Binding));
        // (What holds the first of them, if anything, stays: it goes without it, and is its again once it stands there again.)
        List<Body> within = all.Select(t => t.Body.Frame).ToList();
        Body held = hulls[0].Body.Frame;
        within[0] = null;
        List<Vector3> at = all.Select(t => Of(t.Binding.Node).Origin).ToList(); // (a structure's node is another one in another space)
        var amiss = new List<string>();
        Handover.Leaving l = Handover.Leave(_zone, _a.Body, hulls[0]);
        foreach (var t in all)
            if (_zone.Physics.Bodies.Contains(t.Body)) amiss.Add($"{t.Name} was left behind");
        Handover.Join(l, _zone, l.Position, l.Rotation, l.Velocity);
        for (int i = 0; i < all.Count; i++)
        {
            var t = all[i];
            if (!_zone.Physics.Bodies.Contains(t.Body)) amiss.Add($"{t.Name} has no body in the world");
            if (_zone.Host.BindingOf(t.Body) != t.Binding) amiss.Add($"{t.Name} has no binding");
            if (t.Body.Frame != within[i]) amiss.Add($"{t.Name} isn't in what they were in");
        }
        foreach (Vessel v in hulls)
            if (!v.Attached.Joined || !_zone.Vessels.Contains(v) || _zone.VesselOf(v.Body) != v || !_zone.Physics.StuckFields.Contains(v.Field)) amiss.Add($"{v.Name} isn't in its world's lists");
        if (new[] { _a.Body, _b.Body }.Any(p => !p.Attached.Joined || p.Zone != _zone)) amiss.Add("a sleeper isn't joined to the world");
        Check(amiss.Count == 0, $"{what} goes out of a world and into one whole ({(amiss.Count == 0 ? "each with its body, its binding and what it was in" : string.Join(", ", amiss))})");
        foreach (int x in Play.Drive.Wait(20)) yield return x;
        List<Vector3> now = all.Select(t => Of(t.Binding.Node).Origin).ToList();
        float moved = Enumerable.Range(0, all.Count).Max(i => now[i].DistanceTo(at[i])), read = Enumerable.Range(0, all.Count).Max(i => all[i].Body.WorldPosition.ToGodot().DistanceTo(now[i]));
        Check(moved < 0.1f && read < Near && hulls[0].Body.Frame == held, $"a third of a second later each stands where it stood ({Far(moved)} off at most, {Far(read)} as read, {(hulls[0].Body.Frame == held ? "" : "NOT ")}in what held it; {what})");
    }

    /// <summary>A distance as a person says it: millimetres, metres or kilometres.</summary>
    static string Far(float m) => float.IsPositiveInfinity(m) ? "nowhere" : m < 1f ? $"{m * 1000f:F0} mm" : m < 1000f ? $"{m:F1} m" : $"{m / 1000f:F1} km";
}
