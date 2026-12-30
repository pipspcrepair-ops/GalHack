using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>PLACE beside what is built (<c>--part=built</c>): nothing is ever set down in it, however big and however uneven the ground.</summary>
public partial class PlaceOnLegsTest
{
    /// <summary>
    /// PLACE pressed from all round what is built, so that the first spot it tries is right on it: the start bunker, all but its way out under the ground, a base of the sleeper's own, and the nearest place with
    /// rooms underground, over those. What is set down, crafts and a base, is asked, box by box of its own hull, what built thing it stands in. A big craft's box meets hundreds of the ground's faces on uneven land:
    /// with only so many of them asked for, the bunker under one was never heard of.
    /// </summary>
    IEnumerable<int> BesideWhatIsBuilt(params (Structure Plan, int Ways)[] plans)
    {
        var built = new List<(string What, Func<Vector3> Middle)>();
        void Add(string what, Vessel v) => built.Add((what, () => v.Body.WorldPoint(v.HullShapes.Bounds.GetCenter().ToNumerics()).ToGodot()));
        if (_game.Bunker?.Ruin is { } bunker) Add("the start bunker", bunker);
        Vessel own = null;
        foreach (int x in Place(TestRows.Ours(Starter("Outpost")), Play.FlatSpot(_game.Survivor.WorldFeet, 60f, span: 20f), v => own = v)) yield return x;
        if (own == null) throw new InvalidOperationException($"SET-UP MISS: no base of the sleeper's own to press PLACE beside: {_why}");
        Add("a base of the sleeper's own", own);
        Vector3 here = _game.Survivor.WorldFeet;
        var deep = Zone.Planet.Pois.Select(p => (Site: p, Off: (Zone.Planet.NearestCopy(new Vector3(p.Origin.X, 0f, p.Origin.Z), here) - here with { Y = 0f }).Length()))
            .Where(p => p.Off < 6000f && !p.Site.Family.Buried).OrderBy(p => p.Off).Select(p => p.Site).FirstOrDefault(p => p.Layout is { Underground: true });
        if (deep != null)
        {
            var room = deep.Layout.Modules.Where(m => m.Underground).OrderByDescending(m => m.Max.Y).ThenBy(m => (m.Min.X, m.Min.Y, m.Min.Z)).First(); // (the one nearest the top)
            var at = deep.World(room.Min);
            built.Add(($"the {deep.Family.Name}'s rooms underground", () => new Vector3(at.X + (room.Max.X - room.Min.X) * 0.5f, at.Y, at.Z + (room.Max.Z - room.Min.Z) * 0.5f)));
        }
        else GD.Print("  (no place with rooms underground within 6 km on this world)");
        var inside = new List<string>();
        int pressed = 0, down = 0;
        foreach (var (what, middle) in built)
        {
            if (what.Contains("underground"))
            {
                // (Everything of it that will stand is standing before the first press.)
                _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(middle().X + 90f, middle().Z) + Vector3.Up * 0.3f).ToNumerics());
                foreach (int x in Play.Drive.UntilSettled()) yield return x;
                foreach (int x in Play.Drive.Wait(300)) yield return x;
            }
            foreach (var (plan, ways) in plans)
                for (int k = 0; k < ways; k++)
                {
                    Vector3 way = Vector3.Forward.Rotated(Vector3.Up, k * Mathf.Tau / ways), at = middle();
                    foreach (int x in Press(plan, at - way * (Radius(plan) + 3f), way)) yield return x;
                    pressed++;
                    string which = $"{plan.Name} at {what}, facing {k * 360 / ways} degrees";
                    if (_job.Vessel is not { } v) { GD.Print($"  ({which}: {_job.Why})"); continue; }
                    down++;
                    string stands = StandsIn(v);
                    Vector3 on = v.Body.WorldPosition.ToGodot();
                    GD.Print($"  ({which}: set down at {on:F1}, {new Vector2(on.X - at.X, on.Z - at.Z).Length():F1} m from its middle, {(stands ?? "in nothing built")})");
                    if (stands != null)
                    {
                        inside.Add($"{which}: {stands}");
                        foreach (int x in Snapped(v, $"in {what} {plan.Name} {k * 360 / ways}")) yield return x;
                    }
                    Zone.Remove(v);
                    foreach (int x in Play.Drive.Wait(5)) yield return x;
                }
        }
        if (down == 0) throw new InvalidOperationException($"SET-UP MISS: of {pressed} presses PLACE took none");
        Check(inside.Count == 0, $"PLACE pressed right at something built never sets a craft or a base down in it ({pressed} pressed, {down} set down beside it{All(inside)})");
    }

    /// <summary>What built thing a craft's own hull stands in, each of its boxes 5 cm smaller all round, or null.</summary>
    string StandsIn(Vessel v)
    {
        Transform3D own = GodotMath.WorldTransformOf(v.Body);
        List<Rid> ground = Zone.Streamer.GroundBodies(own.Origin, 2f * v.Body.Shape.Radius);
        int boxes = 0;
        Node first = null;
        foreach (var b in StructureBridge.Colliders(v.Structure).SelectMany(c => c.Boxes))
        {
            Vector3 size = b.Size.ToGodot() - Vector3.One * 0.1f;
            if (size.X <= 0f || size.Y <= 0f || size.Z <= 0f) continue;
            var hits = Zone.Query.Overlaps(new BoxShape3D { Size = size }, own * new Transform3D(Basis.Identity, b.Center.ToGodot()), Mask.Site, 1, ((CollisionObject3D)v.Node).GetRid(), ground);
            if (hits.Count == 0) continue;
            boxes++;
            first ??= hits[0]["collider"].AsGodotObject() as Node;
        }
        return boxes == 0 ? null : $"{boxes} boxes of its hull in {first?.Name ?? "something without a node"}";
    }
}
