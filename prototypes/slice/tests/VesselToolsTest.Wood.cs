using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Player;
using Slice.Vessels;
using N = System.Numerics;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Harvesters and trees (owner, 19 Dec: "consider that we still need to making contact with harvest blades without damaging the blades",
/// "But hulls and blades should take damage when ramming trees, depending on the mass"; 12 Dec: it shreds trees where they stand, it never
/// topples them). Each tier's rig, under power, through a wood of this world's own trees at its working speed: every tree in its way is
/// eaten, none toppled, blades and hull unhurt. The same rig run at a light and a heavy tree too fast, and with its blades stopped: both hurt,
/// worse by the heavy one.
/// </summary>
public partial class VesselToolsTest
{
    static readonly string[] Tiers = { "harvester-t1", "harvester-t2", "harvester-t3" };

    /// <summary>The wood it clears: this long, its trees about this far apart, m.</summary>
    const float WoodLong = 60f, Apart = 8f;

    /// <summary>How hard the rig is driven, m/s², over what its flight assist brakes it with: its own plates only hold it up, and nobody has the stick.</summary>
    const float Drive = 6f;

    /// <summary>The fastest a harvester is worked at, m/s: nothing is hurt by anything slower (physics.json, contacts.safeSpeed).</summary>
    const float WorkSpeed = 7.5f;

    /// <summary>The trees lying where they fell (a while, then they go).</summary>
    HashSet<FallingTree> Lying() => _game.Zone.Trees.GetChildren().OfType<FallingTree>().ToHashSet();

    /// <summary>The hit points gone from its blades, and from everything else.</summary>
    static (float Blades, float Hull) Worn(Vessel v, string id)
    {
        float blades = 0f, hull = 0f;
        foreach (var (_, b) in v.Structure.Blocks())
        {
            float lost = v.Structure.StatsOf(b).MaxHp - b.Hp;
            if (v.Structure.TypeOf(b).Id == id) blades += lost;
            else hull += lost;
        }
        return (blades, hull);
    }

    /// <summary>The rig pushed along a way as an engine would, up to a speed and no faster, till told to stop; its blades running or not.</summary>
    IEnumerable<int> Run(Vessel v, N.Vector3 way, float speed, bool blades, int ticks, Func<bool> done)
    {
        var assist = Game.GameData.Shared.Handling.Assist;
        N.Vector3 line = v.Body.InParentPosition, across = N.Vector3.Cross(way, N.Vector3.UnitY);
        for (int t = 0; t < ticks && !done(); t++)
        {
            if (v.Controller is { } c && (c.Frozen || c.Settling)) c.Wake(v.Body); // (set down at rest: as its pilot's thrust would)
            float now = N.Vector3.Dot(v.Body.InParentVelocity, way), braked = Math.Clamp(now * assist.EaseRate, -assist.MinBrake, assist.MinBrake);
            _game.Zone.Physics.AddForce(v.Body, way * v.Body.Mass * (Math.Clamp((speed - now) * 60f, -Drive, Drive) + braked), ForceKind.Thrust);
            // (and steered back to its line, as whoever flies it would, when a trunk has put it off it)
            float off = N.Vector3.Dot(v.Body.InParentPosition - line, across), drift = N.Vector3.Dot(v.Body.InParentVelocity, across);
            _game.Zone.Physics.AddForce(v.Body, across * v.Body.Mass * (Math.Clamp((Math.Clamp(-2f * off, -2f, 2f) - drift) * 60f, -Drive, Drive) + Math.Clamp(drift * assist.EaseRate, -assist.MinBrake, assist.MinBrake)), ForceKind.Thrust);
            _game.Controls.Primary = blades;
            yield return 0;
        }
        _game.Controls.Primary = false;
    }

    IEnumerable<int> Wood(Catalogue cat, float g)
    {
        GD.Print("-- harvesters through a wood --");
        foreach (WorldChoice world in WorldChoice.Tested.EveryKind().Take(WorldChoice.Kinds.Count))
        {
            if (Grove.Kinds(_game).Count > 0) break;
            GD.Print($"  (set-up: no tree grows on {_game.World}; a world of another kind, {world})");
            foreach (int x in Onto(world)) yield return x;
            cat = _game.Zone.Data.Catalogue;
            g = _game.Zone.Physics.Zone.Strength;
        }
        List<Grove.Kind> kinds = Grove.Kinds(_game);
        if (kinds.Count == 0)
        {
            Fail($"SET-UP MISS: no tree grows on the run's world or on one of any other kind ({_game.World} the last): no wood to clear");
            yield break;
        }
        int site = 0;
        foreach (string id in Tiers)
        {
            float half = cat.Type(id).Size.X / 2f, face = 0.5f - Nose(cat, id).Z;
            float lateral = Nose(cat, id).X + (cat.Type(id).Size.X - 1) * 0.5f;
            var (from, way) = Grove.Strip(_game, WoodLong + 20f, half + 4f, site++);
            Vector3 side = way.Cross(Vector3.Up);
            List<Grove.Stood> wood = Grove.Wood(_game, from, way, 14f, WoodLong, half, Apart, kinds);
            foreach (int x in Arrive(from)) yield return x;
            bool stands = false;
            foreach (int x in Grove.Wait(_game, wood, 22f, () => { }, r => stands = r)) yield return x;
            GD.Print($"  ({id}: a wood of {wood.Count} trees of this world's own before it, {kinds[0]} to {kinds[^1]})");
            if (!stands)
            {
                Fail($"SET-UP MISS: {id}'s wood of {wood.Count} trees isn't all standing after two minutes");
                continue;
            }
            float heading = MathF.Atan2(-way.X, -way.Z);
            Vessel v = null;
            foreach (int x in SetDown(Rig(cat, g, id, drills: Array.Empty<Int3>()), from - side * lateral, heading, got => v = got)) yield return x;
            if (v == null) yield break;
            foreach (int x in Press(v, "harvesters")) yield return x;
            foreach (int x in Hold(60 * 2)) yield return x; // (spun up)
            N.Vector3 ahead = way.ToNumerics(), start = v.Body.InParentPosition;
            float On() => N.Vector3.Dot(v.Body.InParentPosition - start, ahead);
            // What stands in its way: rooted between its drum's ends.
            float Off(Vector3 root) => MathF.Abs((root - v.ToWorld(new N.Vector3(lateral, 0f, -face))).Dot(side));
            List<Grove.Stood> lane = wood.Where(t => Off(t.Root) < half - 0.1f).ToList();
            HashSet<FallingTree> lying = Lying();
            int got0 = v.Storage.Count(StructureWork.Wood), ticks = 0, shot = 0;
            float damage = v.Body.Damage, stuck = 0f, worst = 0f;
            (float, float) worn = Worn(v, id);
            foreach (int x in Run(v, ahead, WorkSpeed, true, 60 * 90, () => On() > WoodLong + 8f || v.Controller == null))
            {
                ticks++;
                worst = MathF.Max(worst, v.Body.InParentVelocity.Length());
                stuck = N.Vector3.Dot(v.Body.InParentVelocity, ahead) < 0.3f ? stuck + 1f / 60f : 0f;
                if (stuck > 20f) break;
                if (_shots != null && shot == 0 && On() > WoodLong * 0.45f)
                {
                    shot++;
                    foreach (int y in Picture(v, way, side, half, $"{id}-wood.png")) yield return y;
                }
                yield return x;
            }
            _game.Controls.Primary = false;
            foreach (int x in _drive.Wait(90)) yield return x;
            float went = On(), mean = went / MathF.Max(1f / 60f, ticks / 60f);
            int left = lane.Count(t => !_game.Zone.Gone(t.Id)), toppled = Lying().Except(lying).Count() + _game.Zone.Toppling;
            (float blades, float hull) = Worn(v, id);
            foreach (Grove.Stood t in lane.Where(t => !_game.Zone.Gone(t.Id)))
                GD.Print($"  (left: a {t.Of}, {(t.Root - v.ToWorld(new N.Vector3(lateral, 0f, -face))).Dot(side):F1} m off the middle of its drum ({half:F1} m to its end), {(_game.Zone.Sighting(t.Id, t.Root, out var seen) ? $"{_game.Zone.PlantHealth(seen).Hp:F0} of {_game.Zone.PlantHealth(seen).Max:F0} hit points left" : "not seen")})");
            foreach (FallingTree f in Lying().Except(lying))
            {
                var of = wood.Where(t => t.Root.DistanceTo(f.Position) < 1f).Select(t => t.Of.ToString()).FirstOrDefault() ?? "tree of the ground's own";
                GD.Print($"  (toppled: a {of}, {(f.Position - v.ToWorld(new N.Vector3(lateral, 0f, -face))).Dot(side):F1} m off the middle of its drum ({half:F1} m to its end), {(f.Position - start.ToGodot()).Dot(way):F0} m on)");
            }
            GD.Print($"  {id} ({v.Body.Mass / 1000f:F0} t): driven at {WorkSpeed:F1} m/s it goes {went:F0} m through the wood in {ticks / 60f:F1} s: working speed {mean:F2} m/s; {lane.Count - left} of {lane.Count} trees in its way eaten, {toppled} toppled, {v.Storage.Count(StructureWork.Wood) - got0} wood");
            Check(went > WoodLong && left == 0 && toppled == 0, $"{id} clears the wood in its way at {mean:F1} m/s, {went:F0} m of it: {left} of {lane.Count} trees left, {toppled} toppled (it eats them where they stand)");
            Check(v.Body.Damage == damage && blades - worn.Item1 <= 0f && hull - worn.Item2 <= 0f, $"{id}'s blades and hull are unhurt by it: {v.Body.Damage - damage:F3} damage, {blades - worn.Item1:F1} hit points off its blades and {hull - worn.Item2:F1} off the rest (at most {worst:F1} m/s)");
            Check(mean > 2.5f, $"{id} works this wood at {mean:F1} m/s, no crawl (2.5 m/s or more: a jog)");
            foreach (int x in Gone(v)) yield return x;
        }
        foreach (int x in Rams(cat, g, kinds)) yield return x;
    }

    IEnumerable<int> Gone(Vessel v)
    {
        if (_game.Survivor.Seated != null) _game.Survivor.StandUp();
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>A picture from ahead and to one side of a rig at work, over the wood it has yet to clear, its blades still running.</summary>
    IEnumerable<int> Picture(Vessel v, Vector3 way, Vector3 side, float half, string name)
    {
        Vector3 at = v.Body.InParentPosition.ToGodot(), eye = at - way * 16f - side * (half + 10f);
        eye.Y = _game.Zone.Grounds.Natural(eye.X, eye.Z);
        foreach (int x in Frame(at + way * 8f, eye + Vector3.Up * 9f)) yield return x;
        Shot(name);
        _game.Survivor.Sit(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>
    /// The smallest harvester's rig and the widest's, each run at a light and a heavy tree too fast with its blades running, and with them
    /// stopped: what the tree met is hurt, the blades like any block (a low crown meets the hull over them first), worse by the heavier.
    /// </summary>
    IEnumerable<int> Rams(Catalogue cat, float g, List<Grove.Kind> kinds)
    {
        GD.Print("-- harvesters rammed into trees --");
        const float Fast = 16f;
        int site = 20;
        foreach (string id in new[] { Tiers[0], Tiers[2] })
            foreach (bool running in new[] { true, false })
            {
                var hurt = new List<(float Damage, bool Where)>();
                var of = new List<string>();
                bool eaten = false;
                foreach (Grove.Kind kind in new[] { kinds[kinds.Count / 4], kinds[^1] })
                {
                    float face = 0.5f - Nose(cat, id).Z, lateral = Nose(cat, id).X + (cat.Type(id).Size.X - 1) * 0.5f;
                    var (from, way) = Grove.Strip(_game, 50f, cat.Type(id).Size.X / 2f + 2f, site++);
                    Vector3 side = way.Cross(Vector3.Up);
                    List<Grove.Stood> tree = Grove.Plant(_game, new[] { (from + way * (face + 14f + kind.Radius), kind) });
                    foreach (int x in Arrive(from)) yield return x;
                    bool stands = false;
                    foreach (int x in Grove.Wait(_game, tree, 40f, () => { }, r => stands = r)) yield return x;
                    Vessel v = null;
                    foreach (int x in SetDown(Rig(cat, g, id, drills: Array.Empty<Int3>()), from - side * lateral, MathF.Atan2(-way.X, -way.Z), got => v = got)) yield return x;
                    if (v == null || !stands)
                    {
                        Fail($"SET-UP MISS: {id}: no {kind} stands before it to be rammed");
                        yield break;
                    }
                    if (running)
                    {
                        foreach (int x in Press(v, "harvesters")) yield return x;
                        foreach (int x in Hold(60 * 2)) yield return x;
                    }
                    HashSet<FallingTree> lying = Lying();
                    float damage = v.Body.Damage;
                    (float Blades, float Hull) was = Worn(v, id);
                    v.Controller.Wake(v.Body);
                    v.Body.InParentVelocity = way.ToNumerics() * Fast;
                    N.Vector3 start = v.Body.InParentPosition;
                    var cells = v.Structure.Blocks().SelectMany(b => Footprint.Cells(b.pos, v.Structure.TypeOf(b.block), b.block.Rot).Select(c => (Cell: c, Blade: v.Structure.TypeOf(b.block).Id == id))).ToList();
                    bool? onBlades = null; // where the first blow that hurt fell
                    void Met(ImpactInfo hit)
                    {
                        if (hit.Body != v.Body || hit.Damage <= 0f || onBlades != null) return;
                        N.Vector3 p = v.Body.InParentToLocal(hit.Point) / v.Structure.Grid.CellSize;
                        float Off(Int3 c) => N.Vector3.Max(N.Vector3.Abs(p - new N.Vector3(c.X, c.Y, c.Z)) - new N.Vector3(0.5f), N.Vector3.Zero).Length();
                        onBlades = cells.Where(c => c.Blade).Min(c => Off(c.Cell)) <= cells.Where(c => !c.Blade).Min(c => Off(c.Cell));
                    }
                    _game.Zone.Physics.Impact += Met;
                    foreach (int x in Run(v, way.ToNumerics(), Fast, running, 90, () => v.Body.Damage > damage || N.Vector3.Dot(v.Body.InParentPosition - start, way.ToNumerics()) > 40f)) yield return x;
                    foreach (int x in _drive.Wait(5)) yield return x;
                    _game.Zone.Physics.Impact -= Met;
                    (float Blades, float Hull) now = v.Controller == null ? (float.MaxValue, float.MaxValue) : Worn(v, id);
                    hurt.Add((v.Body.Damage - damage, onBlades is bool on && (on ? now.Blades > was.Blades : now.Hull > was.Hull)));
                    // (a light one may be through the blades before the hull is on it, even so fast: eaten, not rammed)
                    if (hurt.Count == 1) eaten = running && hurt[0].Damage == 0f && _game.Zone.Gone(tree[0].Id) && !Lying().Except(lying).Any() && _game.Zone.Toppling == 0;
                    of.Add($"a {kind} {v.Body.Damage - damage:F2} damage, {now.Blades - was.Blades:F0} hit points off its blades and {now.Hull - was.Hull:F0} off the hull, met on {(onBlades switch { true => "its blades", false => "its hull", null => "nothing" })}{(_game.Zone.Planet.Felled.Contains(tree[0].Id) ? "" : ", the tree still standing")}");
                    foreach (int x in Gone(v)) yield return x;
                }
                Check((eaten || hurt[0].Where) && hurt[1].Where && hurt[1].Damage > hurt[0].Damage,
                    $"{id} at {Fast:F0} m/s, its blades {(running ? "running" : "stopped")}, is hurt by the tree it rams where it meets it, blades or hull, worse by the heavier{(eaten ? " (the light one it had eaten first)" : "")}: {string.Join("; ", of)}");
            }
    }
}
