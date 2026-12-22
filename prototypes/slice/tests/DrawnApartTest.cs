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
/// What is drawn stands apart from what collides (T2.7 Job B1): a landed craft's body and a bag's, standing on a base's deck, are put
/// into the deck's cabin space at the same true place, as T2.7 slice 2 puts whatever a structure holds there. Both must stay on
/// screen where they were, and the craft must say it is drawn where it is; put back, nothing has changed. In a window the screen is
/// read: the pixels each one covers are those that differ from the same picture with both hidden, and it is still on screen while it covers them.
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
        GD.Print($"  (set-up: {Playthrough.Clearing(zone, site, 26f)} trees and boulders felled round the deck)");
        var plan = new Structure(cat) { Name = "Deck", Mode = CoreMode.Base };
        for (int x = -12; x <= 12; x++)
            for (int z = -12; z <= 12; z++)
                for (int y = -3; y <= 0; y++) plan.Set(new Int3(x, y, z), Building.Make(plan, cat.Type("iron-plated")));
        plan.SetCore(new Int3(12, 1, 12), Building.Make(plan, cat.CoreType), Claim.Sleepers);
        plan.DirtyChunks.Clear();
        const float heading = 0.7f;
        _deck = Vessel.SpawnBase(zone, plan, (site + Vector3.Up * 2f).ToNumerics(), heading);
        float top = _deck.Structure.Grid.CellSize * 0.5f;
        _game.Survivor.PlaceOutside(_deck.ToWorld(new N.Vector3(8f, top + 0.1f, 11f)).ToNumerics());
        _craft = Vessel.Spawn(zone, TestRows.Ours(Scout(cat, zone.Physics.Zone.Strength)), _deck.ToWorld(new N.Vector3(-1f, top + 3f, -3f)).ToNumerics(), heading + 0.5f, landed: true);
        _craft.Settle();
        foreach (int x in Play.Drive.Wait(90)) yield return x;
        _bag = zone.Loot.Spill(Bill.Of(("stone", 5)), _deck.ToWorld(new N.Vector3(1f, top + 0.6f, 6f)), Claim.Sleepers, _game.Local);
        foreach (int x in Harness.Noon(zone)) yield return x;
        foreach (int x in Play.Drive.UntilSettled()) yield return x;
        Vector3 eye = _deck.ToWorld(new N.Vector3(2f, top + 1.6f, 9.5f));
        _game.FixedCamera = new Transform3D(Basis.LookingAt((_deck.ToWorld(new N.Vector3(0f, top + 0.8f, 0f)) - eye).Normalized(), Vector3.Up), eye);
        foreach (int x in Play.Drive.Wait(30)) yield return x;

        N.Vector3 craftAt = _craft.Body.WorldPosition;
        Vector3 bagAt = _bag.Node.GlobalPosition;
        if (!_craft.Controller.Frozen || _craft.Body.ParkedOn != _deck.Body || MathF.Abs(_deck.Body.ToLocal(bagAt.ToNumerics()).Y - top) > 0.05f)
            Fail($"set-up: the craft {_craft.Name} hasn't landed on the deck (parked {_craft.Body.ParkedOn?.Label ?? "on nothing"}) or no bag lies on it ({_deck.Body.ToLocal(bagAt.ToNumerics()).Y - top:F3} m over its top)");

        // The same picture with both hidden: what is behind them.
        Image before = Picture("1-before");
        (_craft.Drawn.Visible, _bag.Node.Visible) = (false, false);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        Image empty = Picture("2-both-hidden");
        (_craft.Drawn.Visible, _bag.Node.Visible) = (true, true);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        Rect2I craftIn = PartOf(Corners(_craft)), bagIn = PartOf(new[] { -1f, 1f }.SelectMany(s => new[] { bagAt + new Vector3(s, 0f, s) * 0.27f, bagAt + new Vector3(s, 0f, -s) * 0.27f + Vector3.Up * Lootables.BagHeight }));
        List<Vector2I> craftOn = window ? Covered(before, empty, craftIn) : null, bagOn = window ? Covered(before, empty, bagIn) : null;
        if (window && (craftOn.Count < Enough || bagOn.Count < Enough)) Fail($"set-up: not both on screen (the craft covers {craftOn.Count} pixels within {craftIn}, the bag {bagOn.Count} within {bagIn})");

        // Into the deck's cabin space, as the sleeper goes into one (Survivor.Join): the same true place, in the deck's frame.
        Node craftFrom = _craft.Node.GetParent(), bagFrom = _bag.Node.GetParent();
        Riding.EnterCabin(_craft.Body, _deck.Body);
        _craft.Node.Reparent(_deck.Cabin, false);
        _craft.Binding.Teleport();
        Transform3D bagWas = _bag.Node.GlobalTransform, frame = _deck.Node.GlobalTransform;
        _bag.Node.Reparent(_deck.Cabin, false);
        _bag.Node.GlobalTransform = frame.AffineInverse() * bagWas;
        foreach (int x in Play.Drive.Wait(20)) yield return x;

        float craftOff = N.Vector3.Distance(_craft.Body.WorldPosition, craftAt), bagOff = (frame * _bag.Node.GlobalPosition).DistanceTo(bagAt);
        if (_craft.Node.GetParent() != _deck.Cabin || _bag.Node.GetParent() != _deck.Cabin || craftOff > 0.01f || bagOff > 0.01f)
            Fail($"set-up: not both bodies in the deck's cabin space at the same true place (the craft {craftOff * 1000f:F1} mm off it, the bag {bagOff * 1000f:F1} mm)");
        Check(Driver.InDrawnWorld(_craft.View), "the craft's hull is in the world drawn");
        Check(Driver.InDrawnWorld(_bag.Node.GetNode<Node3D>("Sack")), "the bag is in the world drawn");
        float says = _craft.DrawTransform.Origin.DistanceTo(craftAt.ToGodot());
        Check(says < 0.01f, $"the craft says it is drawn where it is ({says:F2} m from its true place)");
        Image after = Picture("3-in-the-cabin");
        if (window)
        {
            Check(Still(after, empty, craftOn) > Shown, $"the craft is still on screen where it was (on {Still(after, empty, craftOn):P0} of the pixels it covered)");
            Check(Still(after, empty, bagOn) > Shown, $"the bag is still on screen where it was (on {Still(after, empty, bagOn):P0} of the pixels it covered)");
        }

        // Back out: the control. The same nodes, back in the world's own space, are on screen again.
        Riding.LeaveCabin(_craft.Body);
        _craft.Node.Reparent(craftFrom, false);
        _craft.Binding.Teleport();
        _bag.Node.Reparent(bagFrom, false);
        _bag.Node.GlobalTransform = bagWas;
        foreach (int x in Play.Drive.Wait(20)) yield return x;
        Image back = Picture("4-back");
        if (window && (Still(back, empty, craftOn) <= Shown || Still(back, empty, bagOn) <= Shown))
            Fail($"the control: put back in the world's space, not both on screen where they were (the craft on {Still(back, empty, craftOn):P0} of its pixels, the bag on {Still(back, empty, bagOn):P0})");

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
        _game.QueueFree();
        yield return 0;

        Image Picture(string name)
        {
            if (!window) return null;
            Image image = GetViewport().GetTexture().GetImage();
            if (shots != null) GD.Print(image.SavePng(Path.Combine(shots, $"{name}.png")) == Error.Ok ? $"  saved {shots}/{name}.png" : $"  could not save {name}.png");
            return image;
        }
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
