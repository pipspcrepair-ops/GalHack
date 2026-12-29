using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Deco;
using GalHack.Items;
using Godot;
using PlanetSurface.Poi;
using Slice.Game;
using Slice.Places;
using Layers = GalHack.Physics.Layers;
using PInt3 = PoiGenerator.Gen.Int3;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Hazards go up: on a fresh world, the nearest place whose dressing has two hazards (blasting crates,
/// fuel drums, gas) within one's reach of the other is stood up round the survivor; a bolt's worth of
/// hurt through the first one's hit points sets it off. It goes, the place's blocks round it take the
/// blast, the survivor beside it is hurt, and a moment later (not the same instant) its neighbour follows.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/HazardTest.tscn
/// </summary>
public partial class HazardTest : Node
{
    const int WatchdogMinutes = 10;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(WatchdogMinutes);
        ProcessPhysicsPriority = 100;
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


    /// <summary>A place's dressed room with two hazards in each other's reach: the room, the first and its neighbour.</summary>
    static (PlaceRoom Room, int First, int Next)? Pair(PlaceMemory memory)
    {
        var cat = Decor.Shared.Catalogue;
        foreach (PlaceRoom room in memory.Rooms.Values)
        {
            var taken = memory.DecoTaken.GetValueOrDefault(room.Module) ?? new HashSet<int>();
            var hazards = room.Solid.Where(i => !taken.Contains(i) && cat.Piece(room.Plan.Placements[i].Piece).Blast != null).ToList();
            foreach (int a in hazards)
                foreach (int b in hazards)
                {
                    if (a == b) continue;
                    DecoPlacement pa = room.Plan.Placements[a], pb = room.Plan.Placements[b];
                    float d = new Vector2(pa.X - pb.X, pa.Z - pb.Z).Length();
                    if (d > 1.2f && d < cat.Piece(pa.Piece).Blast.Radius * 0.8f) return (room, a, b);
                }
        }
        return null;
    }

    IEnumerable<int> Scenario()
    {
        foreach (WorldChoice rolled in WorldChoice.Tested.Rerolls().Take(4))
        {
            var game = new Game.Game { Interactive = false, World = rolled, SkipIntro = true };
            AddChild(game);
            var drive = new Driver(game);
            foreach (int x in drive.UntilPlaying()) yield return x;
            Vector3 start = game.Start;
            PoiSite site = null;
            (PlaceRoom Room, int First, int Next) pair = default;
            foreach (PoiSite s in game.Zone.Planet.Pois.Where(s => s.Laid).OrderBy(s => game.Zone.Places.DistanceTo(s, start)).Take(30))
            {
                var memory = new PlaceMemory(s);
                memory.Rooms = Decor.Shared.Plan(memory);
                if (Pair(memory) is not { } found) continue;
                // A floor to stand on well inside the first one's reach (a cramped room may leave none).
                DecoPlacement fp = found.Room.Plan.Placements[found.First];
                var rel = new Vector3(found.Room.Corner.X + fp.X, found.Room.Corner.Y + found.Room.Floor, found.Room.Corner.Z + fp.Z);
                PInt3 st = Free(s, found.Room, rel);
                if (new Vector3(st.X + 0.5f, st.Y + found.Room.Floor + 0.05f, st.Z + 0.5f).DistanceTo(rel) > Decor.Shared.Catalogue.Piece(fp.Piece).Blast.Radius - 1.2f) continue;
                site = s;
                pair = found;
                break;
            }
            if (site == null)
            {
                GD.Print($"  {game.World}: no place near the start has two hazards side by side: the next world");
                game.QueueFree();
                for (int i = 0; i < 5; i++) yield return 0;
                continue;
            }
            // Into the room, a couple of metres from the first hazard, on its floor.
            DecoPlacement first = pair.Room.Plan.Placements[pair.First];
            Vector3 origin = game.Zone.Planet.NearestCopy(new Vector3(site.Origin.X, site.Origin.Y, site.Origin.Z), start);
            Vector3 hazardAt = origin + new Vector3(pair.Room.Corner.X + first.X, pair.Room.Corner.Y + pair.Room.Floor, pair.Room.Corner.Z + first.Z);
            PInt3 stand = Free(site, pair.Room, hazardAt - origin);
            Vector3 feet = origin + new Vector3(stand.X + 0.5f, stand.Y + pair.Room.Floor + 0.05f, stand.Z + 0.5f);
            GD.Print($"  {game.World}: {site.Name} [{site.Family.Id}], {pair.Room.Room.RoomId}: {first.Piece} and {pair.Room.Plan.Placements[pair.Next].Piece}, standing {feet.DistanceTo(hazardAt):F1} m off");
            game.Survivor.PlaceOutside(new System.Numerics.Vector3(feet.X, feet.Y, feet.Z));
            Place place = null;
            DecoHit a = null, b = null;
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed.TotalSeconds < 90)
            {
                place = game.Zone.Places.PlaceOf(site);
                if (place is { Ready: true })
                {
                    a = place.Pieces().FirstOrDefault(h => h.Room.Module == pair.Room.Module && h.Index == pair.First);
                    b = place.Pieces().FirstOrDefault(h => h.Room.Module == pair.Room.Module && h.Index == pair.Next);
                    if (a != null && b != null) break;
                }
                yield return 0;
            }
            Check(a != null && b != null, $"the place stands round the survivor with both hazards in their room ({watch.Elapsed.TotalSeconds:F1} s)");
            if (a == null || b == null) { game.QueueFree(); yield break; }
            // Set down before the place stood, the survivor had no floor there: into the room again now it stands.
            game.Survivor.PlaceOutside(new System.Numerics.Vector3(feet.X, feet.Y, feet.Z));
            foreach (int x in drive.Wait(30)) yield return x;

            // A bolt's hurt, as the tool's shot lands it: through the place's own resolution of what was hit.
            double health = game.Suit.Vitals.Health;
            float off = (game.Survivor.WorldFeet + Vector3.Up * 0.9f).DistanceTo(a.Node.GlobalPosition + Vector3.Up * (a.Piece.Height * 0.5f));
            int blocks = place.Memory.BlockDamage.Count, explosions = game.Zone.Places.Explosions;
            Vector3 middle = a.Node.GlobalPosition + Vector3.Up * (a.Piece.Height * 0.5f);
            // On a painted floor, as in a hangar: the paint is in the very cell the blast begins in, and takes nothing off it.
            if (place.Inst.Blocks.Get(place.CellAt(middle)).IsAir) place.Inst.Blocks.Set(place.CellAt(middle), new PoiGenerator.Gen.Block(PoiGenerator.Gen.BlockType.Plate, PoiGenerator.Gen.Material.Rock, default, PoiGenerator.Gen.Role.Floor));
            GD.Print($"  the blast's middle is in {place.Inst.Blocks.Get(place.CellAt(middle))} at {place.CellAt(middle)} ({place.Stands(middle):F0} hit points in its way), the ground's density there {game.Zone.Grounds.Density(middle):F2}, the floor {pair.Room.Floor:F2} m up its cell, of a blast of {a.Piece.Blast.Damage:F0}");
            // A shot from where the survivor stands, or where something is between them, from over it or from a side of it.
            PoiPlaces.Hit hit = default;
            var between = new List<string>();
            foreach (var (way, muzzle) in new[] { ("the survivor", game.Survivor.WorldEye()), ("over it", middle + Vector3.Up * (a.Piece.Height * 0.5f + 1f)), ("its east", middle + Vector3.Right * 1.5f), ("its west", middle + Vector3.Left * 1.5f), ("its south", middle + Vector3.Back * 1.5f), ("its north", middle + Vector3.Forward * 1.5f) })
            {
                PoiPlaces.Hit met = ShotAt(game, muzzle, a.Node.GlobalPosition + Vector3.Up * 0.3f, out string what);
                if (met.Piece?.Node == a.Node)
                {
                    hit = met;
                    GD.Print($"  shot at from {way}{string.Concat(between)}");
                    break;
                }
                between.Add($"; from {way} it meets {what}");
            }
            Check(hit.Piece != null, $"a shot at the {a.Piece.Name} lands on it{(hit.Piece == null ? string.Concat(between) : "")}");
            if (hit.Piece == null) { game.QueueFree(); yield break; }
            float shots = 0f;
            while (game.Zone.Places.Explosions == explosions && shots < 40)
            {
                game.Zone.Places.Shot(hit, game.Zone.Data.Rules.Tool.ShotDamage);
                shots++;
            }
            Check(game.Zone.Places.Explosions == explosions + 1 && !a.Node.Visible, $"shot through its {a.Piece.Hp} hit points ({shots} shots) it goes up, and is gone");
            Check(b.Node.Visible, "its neighbour isn't set off in the same instant");
            Check(place.Memory.BlockDamage.Count > blocks || place.Memory.Modified, $"the place's blocks round it take the blast ({place.Memory.BlockDamage.Count - blocks} hurt)");
            // Game time, not the wall clock: under --fixed-fps a headless frame can take far less than its 1/60 s.
            ulong blastFrame = Engine.GetPhysicsFrames();
            double GameSecondsSince() => (Engine.GetPhysicsFrames() - blastFrame) / (double)Engine.PhysicsTicksPerSecond;
            foreach (int x in drive.Wait(3)) yield return x;
            Check(game.Suit.Vitals.Health < health, $"the survivor beside it is hurt ({health:F0} to {game.Suit.Vitals.Health:F0} health, {off:F1} m from it, reach {a.Piece.Blast.Radius:F1} m)");
            while (b.Node.Visible && GameSecondsSince() < 3) yield return 0;
            Check(!b.Node.Visible && game.Zone.Places.Explosions >= explosions + 2 && GameSecondsSince() >= PoiPlaces.ChainDelay * 0.8f,
                $"and a moment later its neighbour, the {b.Piece.Name}, follows ({GameSecondsSince():F2} s on)");
            game.QueueFree();
            yield break;
        }
        Check(false, "no world of four had a place with two hazards side by side near its start");
    }

    /// <summary>What a shot from one point through another meets first in a place, and its name.</summary>
    static PoiPlaces.Hit ShotAt(Game.Game game, Vector3 from, Vector3 at, out string what)
    {
        var met = game.Zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(from, at + from.DirectionTo(at) * 0.3f, Layers.World | Layers.Scenery));
        what = "nothing";
        if (met.Count == 0) return default;
        GodotObject solid = met["collider"].AsGodotObject();
        var where = (Vector3)met["position"];
        game.Zone.Places.Resolve(solid, where, (Vector3)met["normal"], out PoiPlaces.Hit hit, (int)met["shape"]);
        what = $"{hit.Piece?.Piece.Name ?? (hit.Place != null ? $"{hit.Place.Inst.Blocks.Get(hit.Cell)}" : $"{(solid as Node)?.Name}")} at {where:F2}";
        return hit;
    }

    /// <summary>A free cell of the room near (but not on) a point in the place's grid: floor under it, room to stand.</summary>
    static PInt3 Free(PoiSite site, PlaceRoom room, Vector3 near)
    {
        var nav = site.Instance.Nav();
        PInt3 best = room.Corner;
        float bestD = float.MaxValue;
        for (int z = 0; z < room.Room.Depth; z++)
            for (int x = 0; x < room.Room.Width; x++)
            {
                var c = new PInt3(room.Corner.X + x, room.Corner.Y, room.Corner.Z + z);
                if (room.Cells.Contains(c) || !nav.Standable(c)) continue;
                float d = MathF.Abs(new Vector2(c.X + 0.5f - near.X, c.Z + 0.5f - near.Z).Length() - 2f);
                if (d < bestD) { bestD = d; best = c; }
            }
        return best;
    }
}
