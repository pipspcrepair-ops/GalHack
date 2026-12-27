using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Items;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// What is drawn stands apart from what collides (T2.7 Job B1): the bodies of a landed craft, a bag and a survival constructor, standing on a
/// base's deck, are put into the deck's cabin space at the same true place, as T2.7 slice 2 puts whatever a structure holds there. All must stay on
/// screen where they were, and the craft must say it is drawn where it is; put back, nothing has changed. In a window the screen is
/// read: the pixels each one covers are those that differ from the same picture without it, and it is still on screen while they do.
/// Then a bag is thrown over the map's edge: it goes round in the air, drawn on its way in every frame, and lies as it came down.
///
/// Run: tools/test.ps1 -Project prototypes/slice -Scene res://tests/DrawnApartTest.tscn -Window
/// (-Extra '--shots=DIR' saves the pictures there.)
/// </summary>
public partial class DrawnApartTest : FocusScene
{
    protected override double WatchdogMinutes => 10;

    /// <summary>A pixel differs by at least this in some channel, 0 to 1; a thing is still on screen where it was while this share of the pixels it covered differ.</summary>
    const float Differs = 0.06f, Shown = 0.8f;

    /// <summary>The fewest pixels a thing covers to be judged by them.</summary>
    const int Enough = 1000;

    Game.Game _game;
    Vessel _deck, _craft;
    Lootable _bag;
    Device _fab;

    // The bag in the air: its place at the last two ticks, and how far off the way between them it was drawn in any frame, m.
    Lootable _thrown;
    Vector3 _tickWas, _tickNow;
    float _off;
    int _drawn;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        Quiet(_game);
        var zone = _game.Zone;
        Catalogue cat = zone.Data.Catalogue;
        bool window = DisplayServer.GetName() != "headless";
        string shots = Arg("shots");
        if (shots != null) Directory.CreateDirectory(shots);

        // STAGING: a base's deck 25 m square, turned, so its frame is not the world's; a scout landed on it and a bag set down before it.
        Vector3 site = Play.FlatSpot(_game.Start, 45f, span: 26f);
        var plan = new Structure(cat) { Name = "Deck", Mode = CoreMode.Base };
        for (int x = -12; x <= 12; x++)
            for (int z = -12; z <= 12; z++)
                for (int y = -3; y <= 0; y++) plan.Set(new Int3(x, y, z), Building.Make(plan, cat.Type("iron-plated")));
        plan.SetCore(new Int3(12, 1, 12), Building.Make(plan, cat.CoreType), Claim.Sleepers);
        plan.DirtyChunks.Clear();
        foreach (int x in Playthrough.ClearPad(zone, site, plan)) yield return x; // (45 m off: its trees are not solid yet, and stood through the deck)
        const float heading = 0.7f;
        _deck = Vessel.SpawnBase(zone, plan, (site + Vector3.Up * 2f).ToNumerics(), heading);
        float top = _deck.Structure.Grid.CellSize * 0.5f;
        _game.Survivor.PlaceOutside(_deck.ToWorld(new N.Vector3(8f, top + 0.1f, 11f)).ToNumerics());
        _craft = Vessel.Spawn(zone, TestRows.Ours(Scout(cat, zone.Physics.Zone.Strength)), _deck.ToWorld(new N.Vector3(-1f, top + 3f, -3f)).ToNumerics(), heading + 0.5f, landed: true);
        _craft.Settle();
        foreach (int x in Play.Drive.Wait(90)) yield return x;
        _bag = zone.Loot.Spill(Bill.Of(("stone", 5)), _deck.ToWorld(new N.Vector3(1f, top + 0.6f, 6f)), Claim.Sleepers, _game.Local);
        Vector3 eye = _deck.ToWorld(new N.Vector3(2f, top + 1.6f, 9.5f)), stand = _deck.ToWorld(new N.Vector3(-1.5f, top, 4.5f)), facing = eye - stand;
        MachineDef machine = zone.Data.Items.Machines.All.First(m => m.ItemId == "survival-constructor");
        _fab = Device.Place(zone, machine, machine.ItemId, stand, MathF.Atan2(-facing.X, -facing.Z), Claim.Sleepers);
        foreach (int x in Harness.Noon(zone)) yield return x;
        foreach (int x in Play.Drive.UntilSettled()) yield return x;
        _game.FixedCamera = new Transform3D(Basis.LookingAt((_deck.ToWorld(new N.Vector3(0f, top + 0.8f, 0f)) - eye).Normalized(), Vector3.Up), eye);
        foreach (int x in Play.Drive.Wait(30)) yield return x;

        N.Vector3 craftAt = _craft.Body.WorldPosition;
        Vector3 bagAt = _bag.Position;
        if (!_craft.Controller.Frozen || _craft.Body.ParkedOn != _deck.Body || MathF.Abs(_deck.Body.InParentToLocal(bagAt.ToNumerics()).Y - top) > 0.05f)
            Fail($"set-up: the craft {_craft.Name} hasn't landed on the deck (parked {_craft.Body.ParkedOn?.Label ?? "on nothing"}) or no bag lies on it ({_deck.Body.InParentToLocal(bagAt.ToNumerics()).Y - top:F3} m over its top)");

        // The same picture without each one, the others there: what is behind it, in the light it has with the others' shadows.
        Image before = Picture("1-before"), noCraft = null, noBag = null, noFab = null;
        foreach (int x in Without(_craft.Drawn, "2-no-craft", i => noCraft = i)) yield return x;
        foreach (int x in Without(_bag.Drawn, "2-no-bag", i => noBag = i)) yield return x;
        foreach (int x in Without(_fab, "2-no-constructor", i => noFab = i)) yield return x;
        Rect2I craftIn = PartOf(Corners(_craft)), bagIn = PartOf(new[] { -1f, 1f }.SelectMany(s => new[] { bagAt + new Vector3(s, 0f, s) * 0.27f, bagAt + new Vector3(s, 0f, -s) * 0.27f + Vector3.Up * Lootables.BagHeight }));
        Rect2I fabIn = PartOf(Enumerable.Range(0, 8).Select(k => _fab.At * new Vector3((k & 1) == 0 ? -0.6f : 0.6f, (k & 2) == 0 ? 0f : 1.3f, (k & 4) == 0 ? -0.45f : 0.45f)));
        List<Vector2I> craftOn = window ? Covered(before, noCraft, craftIn) : null, bagOn = window ? Covered(before, noBag, bagIn) : null, fabOn = window ? Covered(before, noFab, fabIn) : null;
        if (window && (craftOn.Count < Enough || bagOn.Count < Enough || fabOn.Count < Enough))
            Fail($"set-up: not all on screen (the craft covers {craftOn.Count} pixels within {craftIn}, the bag {bagOn.Count} within {bagIn}, the constructor {fabOn.Count} within {fabIn})");

        // Into the deck's cabin space, as the sleeper goes into one (Survivor.Join): the same true place, in the deck's frame.
        Node craftFrom = _craft.Node.GetParent();
        Riding.EnterCabin(_craft.Body, _deck.Body);
        _craft.Node.Reparent(_deck.Cabin, false);
        _craft.Binding.Teleport();
        zone.Hold(_bag, _deck);
        zone.Hold(_fab, _deck);
        foreach (int x in Play.Drive.Wait(20)) yield return x;

        float craftOff = N.Vector3.Distance(_craft.Body.WorldPosition, craftAt), bagOff = (_deck.Node.GlobalTransform * _bag.Collider.GlobalPosition).DistanceTo(bagAt), fabOff = (_deck.Node.GlobalTransform * _fab.Collider.GlobalPosition).DistanceTo(stand);
        if (_craft.Node.GetParent() != _deck.Cabin || _bag.Collider.GetParent() != _deck.Cabin || _fab.Collider.GetParent() != _deck.Cabin || craftOff > 0.01f || bagOff > 0.01f || fabOff > 0.01f)
            Fail($"set-up: not all bodies in the deck's cabin space at the same true place (the craft {craftOff * 1000f:F1} mm off it, the bag {bagOff * 1000f:F1} mm, the constructor {fabOff * 1000f:F1} mm)");
        Check(Driver.InDrawnWorld(_craft.View), "the craft's hull is in the world drawn");
        Check(Driver.InDrawnWorld(_bag.Drawn.GetNode<Node3D>("Sack")), "the bag is in the world drawn");
        Check(MetAboard(_bag), "a look aboard the deck meets the bag's body where it lies");
        Check(Driver.InDrawnWorld(_fab.GetNode<Node3D>("Look")), "the constructor is in the world drawn");
        Check(MetAboard(_fab), "a look aboard the deck meets the constructor's body where it stands");
        double bagC = zone.TemperatureAt(_bag), bagTrueC = zone.TemperatureAt(bagAt, _bag.Up), fabC = zone.TemperatureAt(_fab), fabTrueC = zone.TemperatureAt(stand, Vector3.Up);
        Check(Math.Abs(bagC - bagTrueC) < 1e-3 && Math.Abs(fabC - fabTrueC) < 1e-3,
            $"what a bag and a constructor aboard hold is as cold as where they truly are ({bagC:F3} and {fabC:F3} °C, {bagTrueC:F3} and {fabTrueC:F3} there)");
        float says = _craft.DrawTransform.Origin.DistanceTo(craftAt.ToGodot());
        Check(says < 0.01f, $"the craft says it is drawn where it is ({says:F2} m from its true place)");
        Image after = Picture("3-in-the-cabin");
        if (window)
        {
            Check(Still(after, noCraft, craftOn) > Shown, $"the craft is still on screen where it was (on {Still(after, noCraft, craftOn):P0} of the pixels it covered)");
            Check(Still(after, noBag, bagOn) > Shown, $"the bag is still on screen where it was (on {Still(after, noBag, bagOn):P0} of the pixels it covered)");
            Check(Still(after, noFab, fabOn) > Shown, $"the constructor is still on screen where it was (on {Still(after, noFab, fabOn):P0} of the pixels it covered)");
        }

        // Back out: the control. The same things, back in the world's own space, are on screen again.
        Riding.LeaveCabin(_craft.Body);
        _craft.Node.Reparent(craftFrom, false);
        _craft.Binding.Teleport();
        zone.Hold(_bag, null);
        zone.Hold(_fab, null);
        foreach (int x in Play.Drive.Wait(20)) yield return x;
        Image back = Picture("4-back");
        if (window && (Still(back, noCraft, craftOn) <= Shown || Still(back, noBag, bagOn) <= Shown || Still(back, noFab, fabOn) <= Shown))
            Fail($"the control: put back in the world's space, not all on screen where they were (the craft on {Still(back, noCraft, craftOn):P0} of its pixels, the bag on {Still(back, noBag, bagOn):P0}, the constructor on {Still(back, noFab, fabOn):P0})");

        // The deck taken away as the craft in its cabin space comes out into the world: the craft stands, with all it draws, and the deck is gone with its own.
        Riding.EnterCabin(_craft.Body, _deck.Body);
        _craft.Node.Reparent(_deck.Cabin, false);
        _craft.Binding.Teleport();
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        Riding.LeaveCabin(_craft.Body);
        _craft.Node.Reparent(craftFrom, false);
        _craft.Node.GlobalTransform = GodotMath.TransformOf(_craft.Body); // (its body set out by hand: what it draws still hangs by the deck)
        zone.Remove(_deck);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        Harness.Gathered(_game);

        _game.FixedCamera = null;
        zone.TakeDown(_fab);
        foreach (int x in OverTheEdge(zone)) yield return x;
        Harness.Gathered(_game);
        _game.QueueFree();
        yield return 0;

        IEnumerable<int> Without(Node3D thing, string name, Action<Image> picture)
        {
            thing.Visible = false;
            foreach (int x in Play.Drive.Wait(5)) yield return x;
            picture(Picture(name));
            thing.Visible = true;
            foreach (int x in Play.Drive.Wait(5)) yield return x;
        }

        Image Picture(string name)
        {
            if (!window) return null;
            Image image = GetViewport().GetTexture().GetImage();
            if (shots != null) GD.Print(image.SavePng(Path.Combine(shots, $"{name}.png")) == Error.Ok ? $"  saved {shots}/{name}.png" : $"  could not save {name}.png");
            return image;
        }
    }

    /// <summary>
    /// A bag thrown from past the map's east edge, further out: it goes round in the air (<see cref="Surface.SurfaceZone.Wrap"/>) and comes down
    /// by the sleeper on the west side, where the ground's collision is. In every frame it is drawn between its places at the last two ticks,
    /// both on the side it is on now.
    /// </summary>
    IEnumerable<int> OverTheEdge(Surface.SurfaceZone zone)
    {
        float wide = zone.Planet.Terrain.Width;
        float Natural(float past, float z) => zone.Grounds.Natural((float)Planets.Gen.Mathx.WrapX(past, wide), z);
        // The driest, most level of 64 rows over the edge.
        float row = Enumerable.Range(0, 64).Select(k => zone.Planet.Terrain.Height * (k + 0.5f) / 64f).OrderBy(z =>
        {
            float[] over = new[] { 6f, 10f, 14f, 18f }.Select(past => Natural(past, z)).ToArray();
            bool wet = zone.Planet.Source.WaterSurfaceAt(14f, z, out float sea) && sea > over[2];
            return (wet ? 1000f : 0f) + over.Max() - over.Min();
        }).First();
        foreach (int x in StandAt(_game, new Vector3(18f, 0f, row))) yield return x;
        Vector3 from = new(wide + 6.5f, Natural(6.5f, row) + 1.6f, row), to = new(wide + 14f, Natural(14f, row), row);
        _thrown = zone.Loot.Toss(Bill.Of(("stone", 5)), from, to, "Bag", Lootables.HideColour, Claim.None, null);
        Vector3 heading = _thrown.Drawn.GlobalBasis.Z;
        (_tickWas, _tickNow, _off, _drawn) = (_thrown.Position, _thrown.Position, 0f, 0);
        int round = 0, ticks = 0;
        for (; ticks < 600 && _thrown.Flying != null; ticks++)
        {
            yield return 0;
            _tickWas = _thrown.Position.DistanceTo(_tickNow) > wide * 0.5f ? _thrown.Position : _tickNow;
            if (_tickWas == _thrown.Position) round++;
            _tickNow = _thrown.Position;
        }
        foreach (int x in Play.Drive.Wait(3)) yield return x;
        _tickWas = _tickNow;
        Lootable bag = _thrown;
        _thrown = null;
        Check(round == 1 && _drawn > 10 && _off < 0.02f, $"a bag thrown over the map's edge goes round in the air, drawn on its way in every frame (round {round} times, {_off:F2} m off it at most in {_drawn} frames, {ticks} ticks)");
        Transform3D lies = bag.Drawn.GlobalTransform;
        bool met = zone.Query.Ray(lies * new Vector3(0f, 1f, 0f), lies.Origin, Mask.Use, out QueryHit on) && on.Collider == bag.Collider;
        Check(bag.Flying == null && lies.Origin.DistanceTo(bag.Position) < 0.001f && bag.Position.X is > 0f and < 40f && met && MathF.Abs(lies.Basis.X.Dot(heading)) < 0.001f && lies.Basis.Y.DistanceTo(bag.Up) < 0.001f,
            $"it lies where it came down, its look and its body as one, turned as it was thrown and laid to what is under it (at {bag.Position}, leaning {Mathf.RadToDeg(bag.Up.AngleTo(Vector3.Up)):F0}°, {(met ? "met by a look down on it" : "not met by a look down on it")})");
        bag.Storage.Remove("stone", 5); // emptied, it goes, and all of it (Harness.Gathered)
        foreach (int x in Play.Drive.Wait(3)) yield return x;
    }

    /// <summary>A look down on a thing in the deck's cabin, as one aboard has it, in the deck's frame: its body is the first thing met.</summary>
    bool MetAboard(Surface.IPlaced thing) =>
        WorldQuery.Of(_deck.Cabin).Ray(thing.At * new Vector3(0f, 1.6f, 0f), thing.At.Origin, Mask.Cabin, out QueryHit on) && on.Collider == thing.Collider;

    public override void _Process(double delta)
    {
        if (_thrown == null) return;
        Vector3 at = _thrown.Drawn.GetGlobalTransformInterpolated().Origin, way = _tickNow - _tickWas;
        float along = way.LengthSquared() < 1e-9f ? 0f : Mathf.Clamp((at - _tickWas).Dot(way) / way.LengthSquared(), 0f, 1f);
        _off = MathF.Max(_off, at.DistanceTo(_tickWas + way * along));
        _drawn++;
    }

    /// <summary>The part of the picture some points of the world take up, in its pixels, cut to the screen.</summary>
    Rect2I PartOf(IEnumerable<Vector3> points)
    {
        Vector2 lo = Vector2.Inf, hi = -Vector2.Inf;
        foreach (Vector3 p in points)
        {
            Vector2 on = _game.Camera.UnprojectPosition(p);
            lo = lo.Min(on);
            hi = hi.Max(on);
        }
        return new Rect2I((Vector2I)lo.Floor(), (Vector2I)(hi - lo).Ceil()).Intersection(new Rect2I(Vector2I.Zero, (Vector2I)GetViewport().GetVisibleRect().Size));
    }

    /// <summary>The pixels of a part of two pictures that differ.</summary>
    static List<Vector2I> Covered(Image a, Image b, Rect2I part)
    {
        var on = new List<Vector2I>();
        for (int y = part.Position.Y; y < part.End.Y; y++)
            for (int x = part.Position.X; x < part.End.X; x++)
                if (Differ(a, b, x, y)) on.Add(new Vector2I(x, y));
        return on;
    }

    /// <summary>The share of some pixels that differ between two pictures.</summary>
    static float Still(Image a, Image b, List<Vector2I> of) => of.Count == 0 ? 0f : of.Count(p => Differ(a, b, p.X, p.Y)) / (float)of.Count;

    static bool Differ(Image a, Image b, int x, int y)
    {
        Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
        return MathF.Max(MathF.Abs(p.R - q.R), MathF.Max(MathF.Abs(p.G - q.G), MathF.Abs(p.B - q.B))) > Differs;
    }

    /// <summary>A structure's bounds, the eight corners in the world.</summary>
    static IEnumerable<Vector3> Corners(Vessel v)
    {
        var (min, max) = v.Structure.Bounds();
        N.Vector3 half = new(v.Structure.Grid.CellSize * 0.5f), lo = StructureBridge.CellCenter(v.Structure, min) - half, hi = StructureBridge.CellCenter(v.Structure, max) + half;
        for (int k = 0; k < 8; k++) yield return v.ToWorld(new N.Vector3((k & 1) == 0 ? lo.X : hi.X, (k & 2) == 0 ? lo.Y : hi.Y, (k & 4) == 0 ? lo.Z : hi.Z));
    }

    Structure Scout(Catalogue cat, float g)
    {
        for (int i = 0, seed = Rolled.Next(1 << 24); i < 120; i++)
            if (SmallCraft.Roll(cat, CraftRole.Scout, CraftStyle.Freeholder, seed + i, g) is { } s && Building.Refused(s).Count == 0) return s;
        throw new InvalidOperationException("setup: no scout of 120 rolled");
    }
}
