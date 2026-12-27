using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Poi;
using Slice.Construction;
using Slice.Game;
using Slice.Places;
using Slice.Vessels;
using Cell = TerrainDigging.Terrain.Int3;
using ChunkStore = TerrainDigging.Terrain.ChunkStore;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using StructureVolume = TerrainDigging.Terrain.StructureVolume;
using VolumeKey = TerrainDigging.Terrain.VolumeKey;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>
    /// Rough ground (T4.5), into --dir: --part=ship, the world's ship landed by its home, then set down as the game sets one down where nobody is near on the
    /// spots its search picks at more of its places, the least well fitting first (--stops=N); --part=place, stock craft PLACE puts down from the steepest stands
    /// near the start; --part=base, a small base and a big one on a slope at three heights, their door downhill and uphill; --part=people (with --place=survivor_town),
    /// the ship waiting over one of a town's people and then landed elsewhere, and one of them on a run whose way goes through a landed ship, and through a player's.
    /// </summary>
    IEnumerable<int> RoughView()
    {
        string dir = _args.GetValueOrDefault("dir", "."), part = _args.GetValueOrDefault("part", "ship,place");
        System.IO.Directory.CreateDirectory(dir);
        _game.Visor.Visible = false;
        _game.Mode = GameMode.Creative;
        _game.Zone.Weather.Sim?.Snap(Weather.Model.WeatherKind.Clear);
        Harness.TimeOfDay(_game.Zone, HighSun(_game));
        _game.ClockScale = 0;
        if (part.Contains("ship")) foreach (int x in RoughShips(dir)) yield return x;
        if (part.Contains("place")) foreach (int x in RoughPlace(dir)) yield return x;
        if (part.Contains("people")) foreach (int x in RoughPeople(dir)) yield return x;
        if (part.Contains("base")) foreach (int x in RoughBases(dir)) yield return x;
        _game.FixedCamera = null;
    }

    IEnumerable<int> RoughShips(string dir)
    {
        SkyTraffic sky = _game.Zone.Traffic;
        for (int i = 0; i < 7200 && !sky.Rolled; i++) yield return 0;
        if (sky.Ship is not { } ship) { GD.PrintErr($"rough: no ship ({sky.Missing ?? "its world's roll gives it none"})"); yield break; }
        Vessel v = ship.Vessel;
        for (int i = 0; i < 60 * 60 * 8 && ship.Phase != SkyPhase.Landed; i++) yield return 0;
        ship.Stay(3600f);
        if (_args.GetValueOrDefault("home", "1") == "1") foreach (int x in RoughLook(v, $"{dir}/ship-0-home", $"flown down by {ship.At?.Family.Name}, its search's gap {ship.Down.Gap:F2}{(ship.Down.Wooded ? $", trees round it, {ship.Felled} felled" : "")}", among: ship.Down.Wooded)) yield return x;
        int stops = (int)Num("stops", 2);
        string only = _args.GetValueOrDefault("on", ""), kind = _args.GetValueOrDefault("by", ""); // --on=road, --on=place, --on=wooded: only the spots found on one, in one, among trees; --by=airfield: only by places so named
        var planet = _game.Zone.Planet;
        bool OnRoad(N.Vector3 p)
        {
            var (x, z) = (Planets.Gen.Mathx.WrapX(p.X, planet.Width), Planets.Gen.Mathx.Wrap(p.Z, planet.Height));
            return planet.Source.StampsAt(x, z).Any(i => planet.Source.Stamps[i] is { Shape: GalHack.Terrain.StampShape.Road } road && road.Weight(x, z) > 0.9f);
        }
        var spots = new List<(string At, SkyTraffic.LandingSpot Spot)>();
        var wholes = new HashSet<object>();
        foreach (PoiSite site in _game.Zone.Planet.Pois.Where(p => p.Stamp != null && (p.Whole == null || wholes.Add(p.Whole)) && (only == "place" || p.Occupancy != null || p.Tier >= PoiGenerator.Gen.PoiTier.Town) && p != ship.At && p.Family.Id.Contains(kind)).Take(stops == 0 ? 0 : only == "" ? 12 : 60))
        {
            var q = sky.FindSpot(site, v);
            while (!sky.Advance(q)) yield return 0;
            GD.Print($"rough: {site.Family.Name}: {(q.Spot is { } s ? $"gap {s.Gap:F2}{(s.Wooded ? ", with trees" : "")}" : "no spot")}");
            if (q.Spot is { } spot && (only != "road" || spot.Deck == null && !spot.InPlace && OnRoad(spot.At)) && (only != "place" || spot.InPlace) && (only != "wooded" || spot.Wooded)) spots.Add((site.Family.Name, spot));
            if (only != "" && spots.Count >= stops) break;
        }
        int n = 0;
        foreach (var (at, spot) in spots.OrderByDescending(s => s.Spot.Gap).Take(stops))
        {
            // STAGING: set down as Skyship sets one down out of the collision's reach, and settled when the ground collides, as SkyTraffic does.
            v.Controller.PlaceLanded(v.Body, _game.Zone.Planet.NearestCopy(spot.At.ToGodot(), _game.Survivor.WorldFeet).ToNumerics(), spot.Heading);
            v.Binding.Teleport();
            var fells = spot.Wooded ? sky.InTheWay(v, sky.InTheWayLater(v, spot)) : new();
            _game.Zone.Uproot(fells.Select(f => (f.Plant, f.Root)));
            foreach (int x in RoughLook(v, $"{dir}/ship-{++n}", $"on the spot found {(spot.InPlace ? "in or by" : "by")} {at}, its search's gap {spot.Gap:F2}{(spot.Wooded ? $", trees round it, {fells.Count} felled" : "")}", () => v.Settle(), spot.Wooded)) yield return x;
        }
    }

    /// <summary>
    /// The nearest open level ground out from a town's way in where a craft fits by the landing's rule, and that craft stood there; then one of the town's people sent on a
    /// way that goes straight through its hull at walking height (their own way over the land goes round walls and trees, and knows of no craft).
    /// </summary>
    IEnumerable<int> RoughPeople(string dir)
    {
        var zone = _game.Zone;
        PoiSite site = PlaceSeat.Wanted(_game, "survivor_town") ?? zone.Planet.Pois.FirstOrDefault(p => p.Instance?.Townsfolk != null);
        if (site?.Instance?.Townsfolk == null) { GD.PrintErr("rough: no town (--place=survivor_town)"); yield break; }
        var c0 = site.Instance.Townsfolk.Spots[0].Cell;
        Vector3 camp = zone.Planet.NearestCopy(new Vector3(site.Origin.X + c0.X + 0.5f, site.Origin.Y + c0.Y, site.Origin.Z + c0.Z + 0.5f), _game.Survivor.WorldFeet);
        _game.Survivor.PlaceOutside((camp + Vector3.Up * 0.2f).ToNumerics());
        for (int i = 0; i < 3600 && zone.Places.PlaceOf(site) is not { Ready: true }; i++) yield return 0;
        Town town = zone.Places.PlaceOf(site)?.Memory.Town;
        for (int i = 0; i < 900 && town != null && town.People.Any(p => p.Looks == null || !p.Dead && p.View == null); i++) yield return 0;
        Town.Person who = town?.People.FirstOrDefault(p => !p.Dead && p.Looks != null && p.Figure.Routine?.Moves == "leave") ?? town?.People.FirstOrDefault(p => !p.Dead && p.View != null);
        if (who == null) { GD.PrintErr("rough: the town never stood with its people"); yield break; }
        SkyTraffic sky = zone.Traffic;
        for (int i = 0; i < 7200 && !sky.Rolled; i++) yield return 0;
        Vector3 middle = zone.Planet.NearestCopy(new Vector3((float)site.Center.X, site.Origin.Y, (float)site.Center.Z), _game.Survivor.WorldFeet);

        // The open ground nearest the town a craft fits.
        (N.Vector3 At, float Heading)? Open(Structure s)
        {
            var stands = new Standing(s, new StructureVessel(s, zone.Data.Handling).Legs, zone.Data.Rules.Build.CraftGap);
            float r = RoughGroundSweep.Reach(s), half = MathF.Max(site.Stamp.MaxX - site.Stamp.MinX, site.Stamp.MaxZ - site.Stamp.MinZ) * 0.5f;
            var land = new LandingGround(zone.Planet, zone.Infra, new(), middle.ToNumerics(), half + 200f, stands.Pad);
            for (float ring = half + r + 6f; ring < half + 180f; ring += 8f)
                for (int k = 0; k < 24; k++)
                {
                    var at = middle.ToNumerics() + new N.Vector3(MathF.Cos(k * MathF.Tau / 24f), 0f, MathF.Sin(k * MathF.Tau / 24f)) * ring;
                    if (land.Taken(at, r) || land.FloorAt(at, r) is not { ByDeck: false } floor) continue;
                    if (stands.On(floor, new Basis(Vector3.Up, k), at.X, at.Z) is (var y, 0f)) return (at with { Y = y }, k);
                }
            return null;
        }

        // The world's ship coming down with one of them under it.
        if (sky.Ship is { } ship && Open(ship.Vessel.Structure) is { } spot)
        {
            Vessel v = ship.Vessel;
            foreach (int x in Harness.Noon(zone, middle)) yield return x;
            ship.Bring(site, new SkyTraffic.LandingSpot(spot.At, spot.Heading));
            int left = ship.TurnedAway;
            bool taken = false;
            for (int t = 0; t < 60 * 60 * 10 && ship.Phase != SkyPhase.Landed; t++)
            {
                if (ship.TurnedAway == left) (who.Pos, who.Path, who.Run) = (SkyGround(spot.At.ToGodot(), 0f) - town.World(Vector3.Zero), null, null); // STAGING: they stay there
                Vector3 eye = SkyGround(spot.At.ToGodot() + new Vector3(38f, 0f, 16f), 1.7f); // (the one under it and the ship over them both in it)
                _game.FixedCamera = SkyLook(eye, (ship.TurnedAway == left ? spot.At.ToGodot() + Vector3.Up * 26f : v.Body.InParentPosition.ToGodot()));
                yield return 0;
                if (taken || ship.Waited < 120) continue;
                taken = true;
                GD.Print($"rough: it holds {v.Body.InParentPosition.Y - spot.At.Y:F0} m over where it would stand, somebody under it");
                foreach (int x in Shot($"{dir}/people-waits.png")) yield return x;
            }
            Vector3 stood = v.Body.InParentPosition.ToGodot();
            GD.Print($"rough: it held {ship.LongestWait} ticks over them, was turned away {ship.TurnedAway - left} times, and is {ship.Phase} {new Vector2(stood.X - spot.At.X, stood.Z - spot.At.Z).Length():F0} m from there");
            ship.Stay(3600f);
            Vector3 off = (spot.At.ToGodot() - stood) with { Y = 0f };
            _game.FixedCamera = SkyLook(SkyGround(spot.At.ToGodot() + off.Normalized() * 14f + off.Normalized().Cross(Vector3.Up) * 5f, 9f), stood);
            foreach (int x in _drive.Wait(40)) yield return x;
            foreach (int x in Shot($"{dir}/people-elsewhere.png")) yield return x;
        }

        // Somebody walking where a ship stands: a visiting one's craft, then the player's own.
        foreach (var (name, plan) in new[] { ("visitor", sky.Ship?.Vessel.Structure), ("player", _game.StarterPlan) })
        {
            if (plan == null || Open(plan) is not { } at) { GD.Print($"rough: no open ground by the town for the {name}'s ship"); continue; }
            Structure s = Blueprint.Load(Blueprint.Save(plan), plan.Catalogue, out _);
            Vessel v = Vessel.Spawn(zone, s, at.At, at.Heading, landed: true);
            Vector3 centre = v.Body.InParentPosition.ToGodot();
            _game.Survivor.PlaceOutside(SkyGround(centre + new Vector3(16f, 0f, 16f), 0.2f).ToNumerics());
            foreach (int x in _drive.UntilSettled(40)) yield return x;
            foreach (int x in Harness.Noon(zone, centre)) yield return x; // (at dusk they turn for home)
            foreach (int x in _drive.Wait(60)) yield return x;
            // The line along the hull with the most blocks a walker would be in, 0.3 to 1.7 m over the ground.
            float cell = s.Grid.CellSize;
            bool Hit(Vector3 w) => Enumerable.Range(0, 4).Any(i => s.Has(Cell(w + Vector3.Up * (0.3f + i * 0.45f))));
            Int3 Cell(Vector3 w) { N.Vector3 l = v.Body.InParentToLocal(w.ToNumerics()) / cell; return new Int3((int)MathF.Round(l.X), (int)MathF.Round(l.Y), (int)MathF.Round(l.Z)); }
            Basis turned = v.Body.InParentRotation.ToBasis();
            float reach = RoughGroundSweep.Reach(s) + 4f;
            var (way, inside) = Enumerable.Range(-6, 13).SelectMany(o => new[] { (turned.X, turned.Z), (turned.Z, turned.X) }.Select(a => Enumerable.Range(0, (int)(reach * 2f / 0.5f) + 1)
                .Select(i => SkyGround(centre + a.Item1 * (i * 0.5f - reach) + a.Item2 * (o * 0.5f), 0f)).ToList())).Select(l => (l, l.Count(Hit))).MaxBy(l => l.Item2);
            Vector3 zero = town.World(Vector3.Zero);
            var local = way.Where((_, i) => i % 4 == 0).Select(w => w - zero).ToList();
            who.Pos = local[0];
            who.Path = null;
            who.Run = new ScavRun { Out = local, Round = new List<Vector3> { local[^1] }, Way = local, Leg = 1, Find = local[^1], Length = reach * 2f };
            GD.Print($"rough: {name}'s ship {s.Name}: a way through {inside} of its half metres stood in blocks");
            int through = 0, shot = 0;
            Vector3 alongWay = (way[^1] - way[0]).Normalized(), eye = SkyGround(centre + alongWay.Cross(Vector3.Up) * (reach + 1f) - alongWay * 3f, 1.6f);
            for (int t = 0; t < 60 * 60 && who.Run != null && (who.Pos - local[^1]).Length() > 1.5f; t++)
            {
                Vector3 feet = town.World(who.Pos);
                _game.FixedCamera = SkyLook(eye, feet + Vector3.Up * 1f);
                yield return 0;
                if (!Hit(town.World(who.Pos))) continue;
                through++;
                if (through is not (20 or 80) || shot >= 2) continue;
                foreach (int x in Shot($"{dir}/people-through-{name}-{++shot}.png")) yield return x;
            }
            GD.Print($"rough: {name}'s ship: they were in its blocks for {through} ticks on their way, and ended {(who.Pos - local[^1]).Length():F1} m from its far end");
            zone.Remove(v);
            foreach (int x in _drive.Wait(10)) yield return x;
        }
        _game.FixedCamera = null;
    }

    /// <summary>
    /// The sleeper beside a craft, then it seen low from its side and from off its nose, and what its feet and hull have under them. <paramref name="among"/> trees
    /// nothing is cleared for the eye: it is seen from among them, and from over them.
    /// </summary>
    IEnumerable<int> RoughLook(Vessel v, string file, string what, Action live = null, bool among = false)
    {
        var (min, max) = v.Structure.Bounds();
        float size = (max - min).ToVector3().Length() * v.Structure.Grid.CellSize, near = size * 0.5f + 6f;
        Vector3 at = v.Body.InParentPosition.ToGodot(), right = v.Body.InParentRotation.ToBasis().X, ahead = -v.Body.InParentRotation.ToBasis().Z;
        _game.Survivor.PlaceOutside(SkyGround(at + right * (near + 4f), 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled(40)) yield return x;
        // The places it stands by or in stand up, as anybody's walking up to it has them do.
        var zone = _game.Zone;
        bool By(PoiSite p) => p.Generated && p.Laid && zone.Planet.NearestCopy(new Vector3((float)p.Center.X, at.Y, (float)p.Center.Z), at) is var c && new Vector2(c.X - at.X, c.Z - at.Z).Length() < Math.Max(p.Stamp.MaxX - p.Stamp.MinX, p.Stamp.MaxZ - p.Stamp.MinZ) * 0.5 + size;
        var by = zone.Planet.Pois.Where(By).ToList();
        for (int t = 0; t < 3600 && by.Any(p => zone.Places.PlaceOf(p) is not { Ready: true }); t++) yield return 0;
        foreach (int x in Harness.Noon(zone, at)) yield return x; // (a flight takes minutes: its landing would be in the dark)
        live?.Invoke();
        foreach (int x in _drive.Wait(60)) yield return x;
        // What of them is in its own cells, or under its legs.
        int inside = by.Where(p => zone.Places.PlaceOf(p) is { Ready: true }).Sum(p => LandInYardTest.Within(zone, v, p));
        if (by.Count > 0) GD.Print($"rough:   {string.Join(", ", by.Select(p => p.Name).Distinct())} stands round it ({by.Count(p => zone.Places.PlaceOf(p) is { Ready: true })} of {by.Count}): {inside} of its blocks in the hull");
        at = v.Body.InParentPosition.ToGodot();
        GD.Print($"rough: {System.IO.Path.GetFileName(file)}: {v.Name}, {what}: {RoughFeet(v)}");
        foreach (var (name, way) in new[] { ("side", right), ("nose", (ahead + right * 0.35f).Normalized()) })
        {
            Vector3 eye = SkyGround(at + way * (size * 0.95f + 3f), among && name == "nose" ? _game.Zone.Traffic.Growth + size : 1.7f);
            if (!among) foreach (long id in _game.Zone.Streamer.FloraNear(eye.Lerp(at, 0.4f), size * 0.7f).Select(p => p.Id).ToList()) // STAGING: nothing between
            {
                _game.Zone.Planet.Felled.Add(id);
                _game.Zone.Streamer.Fell(id);
            }
            _game.FixedCamera = SkyLook(eye, at + Vector3.Down * (size * 0.08f));
            foreach (int x in _drive.Wait(40)) yield return x;
            foreach (int x in Shot($"{file}-{name}.png")) yield return x;
        }
        // And whole, from 25 m off its side with nobody in front of it, by the first way round there is nothing between.
        Vector3 mid = at + Vector3.Up * (size * 0.05f);
        Vector3 Wide(float turn) => SkyGround(at + right.Rotated(Vector3.Up, turn) * (size * 0.5f + 25f), 2.2f);
        bool Sees(Vector3 eye) => zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(eye, mid + (eye - mid).Normalized() * size * 0.55f, Mask.Solid.Bits)).Count == 0;
        var ways = new[] { 0f, MathF.PI, 0.4f, -0.4f, MathF.PI + 0.4f, MathF.PI - 0.4f, 0.8f, -0.8f, MathF.PI + 0.8f, MathF.PI - 0.8f }.Select(Wide).ToList();
        Vector3 wide = ways.Where(Sees).Append(ways[0]).First();
        _game.Survivor.PlaceOutside(SkyGround(wide + (wide - at).Normalized() * 5f, 0.2f).ToNumerics());
        _game.FixedCamera = SkyLook(wide, mid);
        foreach (int x in _drive.Wait(60)) yield return x;
        foreach (int x in Shot($"{file}-wide.png")) yield return x;
        _game.FixedCamera = null;
    }

    /// <summary>Each foot's gap to the ground as it is now with its leg all the way out, the hull's lowest over it, and how far the ground falls between its feet.</summary>
    string RoughFeet(Vessel v)
    {
        var grounds = _game.Zone.Grounds;
        GearLeg[] legs = v.Spec?.Legs ?? Array.Empty<GearLeg>();
        var hips = legs.Select(l => v.Body.InParentPoint(l.Hip).ToGodot()).ToList();
        var tops = hips.Select(h => grounds.Top(h.X, h.Z)).ToList();
        float belly = v.Structure.Cells().GroupBy(c => (c.pos.X, c.pos.Z)).Min(g =>
        {
            Vector3 p = v.Body.InParentPoint(StructureBridge.CellCenter(v.Structure, g.MinBy(c => c.pos.Y).pos)).ToGodot();
            return p.Y - v.Structure.Grid.CellSize * 0.5f - grounds.Top(p.X, p.Z);
        });
        string feet = legs.Length == 0 ? "no legs" : $"its feet {string.Join(", ", hips.Select((h, i) => MathF.Max(0f, h.Y - tops[i] - legs[i].Length).ToString("F2")))} m off the ground, which falls {tops.Max() - tops.Min():F2} m between them";
        return $"{feet}, its hull's lowest {belly:F2} m over it";
    }

    /// <summary>From many stands round the start, those PLACE finds the least fitting spot ahead of for a plan; pressed there.</summary>
    IEnumerable<int> RoughPlace(string dir)
    {
        var random = GalHack.Testing.Rolls.From(WorldChoice.Tested.Seed);
        var starters = _game.Menu.Root.Blueprints.Library.Starters.Where(e => e.Plan != null).Select(e => e.Plan).ToList();
        foreach (Structure plan in new[] { _game.StarterPlan, starters.First(p => p.Name == "Hover Rover"), starters.Where(p => p.Mode == CoreMode.Flight).MaxBy(p => p.Count) })
        {
            var stands = new Standing(plan, new StructureVessel(plan, _game.Zone.Data.Handling).Legs, _game.Zone.Data.Rules.Build.CraftGap);
            (Vector3 At, float Yaw, float Gap)? worst = null;
            for (int i = 0; i < 40; i++)
            {
                float a = (float)random.NextDouble() * MathF.Tau, d = 40f + (float)random.NextDouble() * 600f;
                Vector3 stand = SkyGround(_game.Start + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * d, 0.2f);
                _game.Survivor.PlaceOutside(stand.ToNumerics());
                _game.Survivor.Yaw = (float)random.NextDouble() * MathF.Tau;
                yield return 0;
                if (!_game.Builder.FindSite(plan, out Transform3D f, out _)) continue;
                float gap = stands.On(Underfoot.Here(_game.Zone, f.Origin, f.Origin.X, f.Origin.Z, 40f, 0f), f.Basis, f.Origin.X, f.Origin.Z)?.Gap ?? 0f;
                if (worst is not { } w || gap > w.Gap) worst = (stand, _game.Survivor.Yaw, gap);
            }
            if (worst is not { } from) { GD.Print($"rough: PLACE found no spot for the {plan.Name} from 40 stands"); continue; }
            _game.Survivor.PlaceOutside(from.At.ToNumerics());
            foreach (int x in _drive.UntilSettled(40)) yield return x;
            (_game.Survivor.Yaw, _game.Survivor.Pitch) = (from.Yaw, 0f);
            foreach (int x in _drive.Wait(20)) yield return x;
            WholePlacement job = _game.Builder.PlaceWhole(plan);
            for (int t = 0; t < 1800 && !job.Done; t++) yield return 0;
            if (job.Vessel is not { } v) { GD.Print($"rough: PLACE of the {plan.Name}: {job.Why}"); continue; }
            for (int t = 0; t < 600 && (v.PendingShapes > 0 || v.View.Waiting > 0); t++) yield return 0;
            foreach (int x in RoughLook(v, $"{dir}/place-{Slug(plan.Name)}", $"the worst of 40 presses, {from.Gap:F2} left there; found in {job.SiteMs:F0} ms")) yield return x;
        }
    }

    /// <summary>
    /// A small base (manufacturing's Workshop: the slice has no small one in stock) and the stock Outpost on a slope (--slope=percent), set down as PLACE sets a base down (the plants felled, its blocks clearing the ground they
    /// overlap) with its foot at the highest ground under it, half way, and the lowest: each from its side, from before its door, and inside. Its door downhill, then
    /// uphill on another site. The highest first: what a lower one clears takes in what the last one did, so the three stand on the same ground.
    /// </summary>
    IEnumerable<int> RoughBases(string dir)
    {
        const int DoorKey = -7789; // STAGING: whose volumes the cleared ones are
        var zone = _game.Zone;
        var bases = _game.Menu.Root.Blueprints.Library.Starters.Where(e => e.Plan?.Mode == CoreMode.Base).Select(e => e.Plan).OrderBy(p => p.Count).ToList();
        bases.Insert(0, Blueprint.Load(System.IO.File.ReadAllText(ProjectSettings.GlobalizePath("res://../manufacturing/data/blueprints/workshop.gbp")), zone.Data.Catalogue, out _));
        GD.Print($"rough: bases: {string.Join(", ", bases.Select(p => $"{p.Name} {p.Count}"))}");
        string[] names = _args.TryGetValue("bases", out string only) ? only.Split(',') : new[] { "Workshop", "Outpost" };
        var used = new List<Vector3>();
        foreach (Structure plan in names.Select(n => bases.FirstOrDefault(p => p.Name == n)).Where(p => p != null))
        {
            var (min, max) = plan.Bounds();
            float cell = plan.Grid.CellSize;
            Vector3 lo = (new Vector3(min.X, min.Y, min.Z) - Vector3.One * 0.5f) * cell, hi = (new Vector3(max.X, max.Y, max.Z) + Vector3.One * 0.5f) * cell, centre = (lo + hi) * 0.5f;
            float wide = MathF.Max(hi.X - lo.X, hi.Z - lo.Z), size = (hi - lo).Length();
            // Its front door: the one nearest an edge of its plan, the way it faces out over that edge, and how far off the edge is.
            (Vector3 At, Vector3 Out, float Edge) front = plan.Blocks().Where(b => plan.TypeOf(b.block).IsDoor).Select(b => new Vector3(b.pos.X, b.pos.Y, b.pos.Z) * cell)
                .SelectMany(p => new (Vector3 At, Vector3 Out, float Edge)[] { (p, Vector3.Right, hi.X - p.X), (p, Vector3.Left, p.X - lo.X), (p, Vector3.Back, hi.Z - p.Z), (p, Vector3.Forward, p.Z - lo.Z) })
                .OrderBy(d => d.Edge).FirstOrDefault();
            if (front.Out == default) { GD.Print($"rough: the {plan.Name} has no door"); continue; }
            foreach (bool downhill in new[] { true, false })
            {
                if (RoughSlope(wide, (float)Num("slope", 18) / 100f, used) is not { } slope) { GD.Print($"rough: no slope for the {plan.Name}"); break; }
                used.Add(slope.Site);
                Vector3 faces = downhill ? slope.Down : -slope.Down, side = slope.Down.Cross(Vector3.Up).Normalized();
                float heading = SkyPilot.HeadingOf(faces.ToNumerics()) - SkyPilot.HeadingOf(front.Out.ToNumerics());
                var basis = new Basis(Vector3.Up, heading);
                Vector3 origin = slope.Site - basis * new Vector3(centre.X, 0f, centre.Z);
                float top = float.MinValue, low = float.MaxValue;
                for (int i = 0; i <= 8; i++)
                    for (int j = 0; j <= 8; j++)
                    {
                        Vector3 p = origin + basis * new Vector3(Mathf.Lerp(lo.X, hi.X, i / 8f), 0f, Mathf.Lerp(lo.Z, hi.Z, j / 8f));
                        float h = zone.Grounds.Natural(p.X, p.Z);
                        (top, low) = (MathF.Max(top, h), MathF.Min(low, h));
                    }
                foreach (var (name, share, dug) in new[] { ("high", 1f, false), ("middle", 0.5f, false), ("low", 0f, false), ("middle-door", 0.5f, true), ("low-door", 0f, true) })
                {
                    origin.Y = (share == 0.5f ? _game.Builder.FootAt(plan, WayOut.Of(plan).ToList(), basis, origin, low, top) : MathF.Max(low, Mathf.Lerp(low, top, share) - cell * 0.5f)) - lo.Y; // (half way is where PLACE sets one down)
                    _game.Survivor.PlaceOutside(SkyGround(slope.Site + slope.Down * (size + 10f), 0.2f).ToNumerics());
                    foreach (int x in _drive.UntilSettled(40)) yield return x;
                    foreach (int x in Harness.Noon(zone, slope.Site)) yield return x;
                    _game.Builder.FellUnder(plan, new Transform3D(basis, origin));
                    Structure s = Blueprint.Load(Blueprint.Save(plan), plan.Catalogue, out _);
                    Vessel v = Vessel.SpawnBase(zone, s, origin.ToNumerics(), heading);
                    v.ClearGround(rooms: true); // (as PLACE does, all at once)
                    var rooms = RoomsOf(v);
                    Vector3 door = v.Body.InParentPoint(front.At.ToNumerics()).ToGodot(), before = door + faces * (front.Edge + 1f);
                    float sill = door.Y - cell * 0.5f, bank = 0f;
                    if (dug)
                    {
                        // STAGING: the earth from before its door, 3 m wide, open to the sky and 3 m out from its plan's edge, by the clearing a block's placing does, and let go of as
                        // when a block is taken off, so the hole is drawn as the hole it is.
                        List<(VolumeKey, StructureVolume)> Parts(int owner, IEnumerable<Int3> cells) => cells.Distinct()
                            .Select(c => (new VolumeKey(owner, c.X, c.Y, c.Z), new StructureVolume(v.Body.InParentPoint(StructureBridge.CellCenter(v.Structure, c)), v.Body.InParentRotation, new N.Vector3(cell)))).ToList();
                        zone.Edits.ClearForStructure(Parts(DoorKey, OpenBefore(v, front.At, front.Out, front.Edge + 3f, 1.5f, MathF.Max(3f, top - sill + 1f)).Except(rooms.Select(r => r.Cell))));
                        zone.Edits.ReleaseStructures(DoorKey);
                        Vector3 end = door + faces * (front.Edge + 4f);
                        bank = zone.Grounds.Top(end.X, end.Z) - sill;
                    }
                    for (int t = 0; t < 600 && (v.PendingShapes > 0 || v.View.Waiting > 0); t++) yield return 0;
                    foreach (int x in _drive.UntilSettled(40)) yield return x;
                    // The sleeper by its door, for the scale, and so that the ground is solid there: before it, a little to the side.
                    Vector3 stands = door + faces * (front.Edge + 1.2f) - side * 1.1f;
                    stands.Y = zone.Grounds.Top(stands.X, stands.Z) + 0.05f;
                    _game.Survivor.PlaceOutside(stands.ToNumerics());
                    foreach (int x in _drive.UntilSettled(40)) yield return x;
                    foreach (int x in _drive.Wait(90)) yield return x;
                    string what = $"{plan.Name} door {(downhill ? "downhill" : "uphill")}, {name}";
                    Vector3 middle = v.Body.InParentPoint(centre.ToNumerics()).ToGodot();
                    GD.Print($"rough: {what}: the ground falls {top - low:F1} m under it (a {slope.Grade * 100f:F0}% slope); before its door the ground is {zone.Grounds.Top(before.X, before.Z) - sill:F2} m over the door's foot{(dug ? $", and past what was cleared before it {bank:F2} m" : "")}; {zone.Planet.Palette.BiomeAt(Planets.Gen.Mathx.WrapX(slope.Site.X, zone.Planet.Width), Planets.Gen.Mathx.Wrap(slope.Site.Z, zone.Planet.Height))}, {slope.Site.Y:F0} m up");
                    float ceiling = RoughRooms(v, rooms, door - faces * 2.5f, what);

                    string file = $"{dir}/base-{Slug(plan.Name)}-{(downhill ? "downhill" : "uphill")}-{name}";
                    // From its side, the slope running across the picture: from the side its tall part stands nearest, its foot in the middle.
                    Vector3 view = side;
                    (float Near, float Across, Vector3 Middle) seen = TallFrom(v, view, slope.Down), other = TallFrom(v, -view, slope.Down);
                    if (other.Near < seen.Near) (view, seen) = (-side, other);
                    Vector3 foot = seen.Middle with { Y = v.Body.InParentPoint(lo.ToNumerics()).Y };
                    Vector3 eye = foot + view * MathF.Max(seen.Across * 0.5f + 3f, seen.Near + 4f);
                    eye.Y = MathF.Max(SkyGround(eye, 1.6f).Y, foot.Y + 1.6f);
                    foreach (int x in RoughShot(eye, foot + Vector3.Up * 1.2f, size, $"{file}-side.png")) yield return x;
                    eye = SkyGround(door + faces * (front.Edge + 9f) + side * 2.5f, 1.8f);
                    foreach (int x in RoughShot(eye, door + Vector3.Up * 0.5f, 12f, $"{file}-door.png")) yield return x;
                    // Just inside its door, over whatever ground is drawn in the room, under its ceiling.
                    eye = door - faces * 1.6f;
                    float up = 1.2f, most = ceiling - eye.Y - 0.3f;
                    var (boxLo, boxHi) = (door - Vector3.One * 12f, door + Vector3.One * 12f);
                    var drawn = new GroundFaces(zone, boxLo, boxHi);
                    bool Under(float h) => Enumerable.Range(0, 6).Any(k => drawn.Density(eye - faces * k * 0.4f + Vector3.Up * (h - 0.35f)) > 0f);
                    while (up + 0.1f < most && Under(up)) up += 0.1f;
                    bool full = Under(up);
                    if (full) up = 1.2f;
                    eye += Vector3.Up * up;
                    GD.Print($"rough:   the picture inside is taken {eye.Y - sill:F1} m over the floor{(full ? ", in the ground: it stands to the ceiling there" : "")}");
                    var lamp = new OmniLight3D { OmniRange = 25f, LightEnergy = 2.5f, Position = eye + Vector3.Up * 0.2f }; // STAGING: the Workshop has no lights of its own
                    zone.AddChild(lamp);
                    foreach (int x in RoughShot(eye, door - faces * 7f + Vector3.Up * MathF.Min(0f, up - 1.8f), 0f, $"{file}-in.png")) yield return x;
                    // And out through it, open: what the ground before it shows from inside.
                    var feet = zone.Doors.Feet;
                    zone.Doors.Feet = () => new[] { door - faces * 0.8f }; // STAGING: it opens as for somebody inside it
                    foreach (int x in RoughShot(door - faces * 3.2f + Vector3.Up * 1.2f, door + faces * 2f + Vector3.Up * 0.9f, 0f, $"{file}-out.png")) yield return x;
                    zone.Doors.Feet = feet;
                    lamp.QueueFree();
                    _game.FixedCamera = null;
                    zone.Remove(v);
                    // STAGING: the ground as the world made it again, so the next height isn't set down in this one's hole.
                    ChunkStore store = zone.Planet.Terrain.Store;
                    zone.Streamer.MarkDirty(store.ReplaceStateWith(new ChunkStore(store.Base)));
                    foreach (int x in _drive.Wait(60)) yield return x;
                    GD.Print($"rough:   {store.RemovedCount} cells dug and {store.Volumes.Count} blocks' volumes left in the ground after it");
                }
            }
        }
    }

    /// <summary>A base's rooms: its empty cells with a block of it somewhere under and over them, and the block over each.</summary>
    static List<(Int3 Cell, Int3 Over)> RoomsOf(Vessel v)
    {
        var rooms = new List<(Int3, Int3)>();
        foreach (var column in v.Structure.Cells().GroupBy(c => (c.pos.X, c.pos.Z)))
        {
            var full = column.Select(c => c.pos.Y).ToHashSet();
            for (int y = full.Min() + 1; y < full.Max(); y++)
                if (!full.Contains(y)) rooms.Add((new Int3(column.Key.X, y, column.Key.Z), new Int3(column.Key.X, full.Where(f => f > y).Min(), column.Key.Z)));
        }
        return rooms;
    }

    /// <summary>The empty cells before a door, from its foot up, out over a stretch.</summary>
    static IEnumerable<Int3> OpenBefore(Vessel v, Vector3 at, Vector3 way, float reach, float half, float high)
    {
        float cell = v.Structure.Grid.CellSize;
        Vector3 across = way.Cross(Vector3.Up);
        for (float o = cell; o <= reach + 0.01f; o += cell)
            for (float a = -half + cell * 0.5f; a < half; a += cell)
                for (float h = 0f; h < high; h += cell)
                {
                    Vector3 p = (at + way * o + across * a + Vector3.Up * h) / cell;
                    var c = new Int3(Mathf.RoundToInt(p.X), Mathf.RoundToInt(p.Y), Mathf.RoundToInt(p.Z));
                    if (!v.Structure.SolidAt(new N.Vector3(c.X, c.Y, c.Z))) yield return c;
                }
    }

    /// <summary>A base's tall part (its columns of blocks over 2 m high: not a pad, not a step) from one side: how far off its middle its face is, how wide it is that way, and its middle.</summary>
    static (float Near, float Across, Vector3 Middle) TallFrom(Vessel v, Vector3 from, Vector3 across)
    {
        float cell = v.Structure.Grid.CellSize, near = float.MinValue, lo = float.MaxValue, hi = float.MinValue, back = float.MaxValue, all = float.MinValue;
        foreach (var column in v.Structure.Cells().GroupBy(c => (c.pos.X, c.pos.Z)))
        {
            Vector3 p = v.Body.InParentPoint(StructureBridge.CellCenter(v.Structure, column.First().pos)).ToGodot();
            float d = p.Dot(from), a = p.Dot(across);
            all = MathF.Max(all, d);
            if (column.Max(c => c.pos.Y) - column.Min(c => c.pos.Y) < 2f / cell) continue;
            (near, back) = (MathF.Max(near, d), MathF.Min(back, d));
            (lo, hi) = (MathF.Min(lo, a), MathF.Max(hi, a));
        }
        Vector3 middle = from * near + across * (lo + hi) * 0.5f; // (level axes: its height is asked for apart)
        return (all - near, hi - lo + cell, middle);
    }

    /// <summary>
    /// What ground stands in a base's rooms, three ways: as <c>Grounds.Solid</c> counts it, as it is drawn (its meshes' own triangles) and as it is solid (a ray on
    /// its collision), over every column of the rooms, and at one spot in full. Gives the height of the ceiling at the spot asked nearest.
    /// </summary>
    float RoughRooms(Vessel v, List<(Int3 Cell, Int3 Over)> rooms, Vector3 near, string what)
    {
        var zone = _game.Zone;
        float cell = v.Structure.Grid.CellSize, ceiling = near.Y + 1f, nearest = float.MaxValue;
        Vector3 World(Int3 c) => v.Body.InParentPoint(StructureBridge.CellCenter(v.Structure, c)).ToGodot();
        var stretches = rooms.GroupBy(r => r.Over).Select(g => (Low: World(g.MinBy(r => r.Cell.Y).Cell), High: World(g.Key).Y - cell * 0.5f)).ToList();
        // The drawn ground's triangles round it.
        var faces = new List<(Vector3 A, Vector3 B, Vector3 C)>();
        Vector3 mid = v.Body.InParentPoint(N.Vector3.Zero).ToGodot();
        foreach (var (mesh, offset) in zone.Streamer.DrawnVoxels())
        {
            if ((mesh.GetAabb().GetCenter() + offset - mid).Length() > 60f) continue;
            Vector3[] tris = mesh.GetFaces();
            for (int i = 0; i + 2 < tris.Length; i += 3) faces.Add((tris[i] + offset, tris[i + 1] + offset, tris[i + 2] + offset));
        }
        var space = zone.GetWorld3D().DirectSpaceState;
        var drawn = new GroundFaces(zone, mid - Vector3.One * 30f, mid + Vector3.One * 30f);
        int counted = 0, drawnCells = 0, over = 0, sheets = 0, hidden = 0, apart = 0, stuck = 0;
        float worst = 0f, deepest = 0f;
        (Vector3 At, float Floor, float High, float? Counted, float? Rule, float? Drawn, float? Hit) spot = default;
        float best = float.MinValue;
        foreach (var (Low, High) in stretches)
        {
            float floor = Low.Y - cell * 0.5f;
            // The highest face of the ground in the room at this column, by each: null for none.
            float? Top(Func<Vector3, float> density)
            {
                for (float y = High - 0.02f; y > floor + 0.02f; y -= 0.05f)
                    if (density(Low with { Y = y }) > 0f) return y;
                return null;
            }
            float? byCount = Top(zone.Grounds.Density), byRule = Top(drawn.Density), byMesh = null, byRay = null;
            foreach (var (A, B, C) in faces)
            {
                if (MathF.Max(A.X, MathF.Max(B.X, C.X)) < Low.X || MathF.Min(A.X, MathF.Min(B.X, C.X)) > Low.X || MathF.Max(A.Z, MathF.Max(B.Z, C.Z)) < Low.Z || MathF.Min(A.Z, MathF.Min(B.Z, C.Z)) > Low.Z) continue;
                float d = (B.Z - C.Z) * (A.X - C.X) + (C.X - B.X) * (A.Z - C.Z);
                if (MathF.Abs(d) < 1e-9f) continue;
                float a = ((B.Z - C.Z) * (Low.X - C.X) + (C.X - B.X) * (Low.Z - C.Z)) / d, b = ((C.Z - A.Z) * (Low.X - C.X) + (A.X - C.X) * (Low.Z - C.Z)) / d;
                if (a < 0f || b < 0f || a + b > 1f) continue;
                float y = a * A.Y + b * B.Y + (1f - a - b) * C.Y;
                if (y > floor + 0.02f && y < High && !(byMesh > y)) byMesh = y;
            }
            var skip = new Godot.Collections.Array<Rid>();
            for (int n = 0; n < 12; n++)
            {
                var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(Low with { Y = High - 0.01f }, Low with { Y = floor + 0.02f }, GalHack.Physics.Layers.World, skip));
                if (hit.Count == 0) break;
                if (hit["collider"].AsGodotObject() is Node body && body.Name.ToString().StartsWith("Ground ")) { byRay = hit["position"].AsVector3().Y; break; }
                skip.Add(hit["rid"].AsRid());
            }
            for (float y = Low.Y; y < High; y += cell)
            {
                if (zone.Grounds.Solid(Low with { Y = y })) counted++;
                if (drawn.Density(Low with { Y = y }) > 0f) drawnCells++;
            }
            if (byMesh is float m) { sheets++; deepest = MathF.Max(deepest, m - floor); }
            else if (byRule != null) hidden++; // earth to its ceiling: its face is cut off by the blocks round it, so none is drawn and none is solid
            if ((byMesh == null) != (byRay == null)) apart++;
            else if (byMesh is float seen && byRay is float solid) worst = MathF.Max(worst, MathF.Abs(seen - solid));
            if (byCount != null) over++;
            // (Somebody on the floor there, with no ground drawn or solid up to their head, whom the game would take for stuck in the ground.)
            if (byMesh == null && byRay == null && TerrainDigging.Terrain.StuckResolver.IsInsideTerrain(zone.Planet.Terrain.Store, (Low with { Y = floor }).ToNumerics(), new(1.8f, 0.35f))) stuck++;
            float flat = ((Low - near) with { Y = 0f }).Length();
            if (MathF.Abs(Low.Y - near.Y) < 1.5f && flat < nearest) (nearest, ceiling) = (flat, High);
            float shown = (byMesh ?? floor) - (byCount ?? floor) - flat * 0.01f; // (the spot printed: where the two differ most, near the door for choice)
            if (shown > best) (best, spot) = (shown, (Low, floor, High, byCount, byRule, byMesh, byRay));
        }
        string Over(float? y) => y is float h ? $"{h - spot.Floor:F2} m" : "none";
        GD.Print($"rough:   its rooms: {rooms.Count} cells in {stretches.Count} columns; by Grounds.Solid {counted} cells stand in the ground (ground in {over} columns); as the ground is drawn {drawnCells} cells");
        GD.Print($"rough:   the ground's face is drawn in {sheets} columns, {deepest:F2} m over the floor at most; the drawn face and the solid one lie up to {worst:F2} m apart, and {apart} columns have only one of them; {hidden} columns are full of earth to the ceiling with none of it drawn; on the floor of {stuck} with none drawn or solid, the game takes somebody for stuck in the ground");
        GD.Print($"rough:   at one spot, {spot.At.X:F1}, {spot.Floor:F1}, {spot.At.Z:F1}, over the floor: counted {Over(spot.Counted)}, drawn {Over(spot.Drawn)}, solid {Over(spot.Hit)}, by the mesh's own rule {Over(spot.Rule)}; ceiling {spot.High - spot.Floor:F1} m");
        return ceiling;
    }

    /// <summary>The dry open site near the start whose ground is nearest an even slope of a grade, falling along one of the world's axes (PLACE's quarter turns), off the sites used.</summary>
    (Vector3 Site, Vector3 Down, float Grade)? RoughSlope(float wide, float grade, List<Vector3> used)
    {
        var random = GalHack.Testing.Rolls.From(WorldChoice.Tested.Seed);
        var planet = _game.Zone.Planet;
        (Vector3 Site, Vector3 Down, float Grade)? best = null;
        float least = float.MaxValue;
        for (int n = 0; n < 20000; n++)
        {
            float a = (float)random.NextDouble() * MathF.Tau, d = 60f + (float)random.NextDouble() * 3000f, r = wide * 0.5f;
            Vector3 c = SkyGround(_game.Start + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * d, 0f);
            if (used.Any(u => u.DistanceTo(c) < wide * 3f)) continue;
            bool open = true;
            var h = new float[9];
            for (int k = 0; k < 9 && open; k++)
            {
                Vector3 p = SkyGround(c + new Vector3(k % 3 - 1, 0f, k / 3 - 1) * r, 0f);
                h[k] = p.Y;
                open = (_game.Zone.Water == null || !_game.Zone.Water.LiquidAt(p.X, p.Z, out _)) && !planet.Source.StampsAt(Planets.Gen.Mathx.WrapX(p.X, planet.Width), Planets.Gen.Mathx.Wrap(p.Z, planet.Height)).Any();
            }
            if (!open) continue;
            float gx = (h[2] + h[5] + h[8] - h[0] - h[3] - h[6]) / (3f * wide), gz = (h[6] + h[7] + h[8] - h[0] - h[1] - h[2]) / (3f * wide);
            float mean = h.Average(), bumps = Enumerable.Range(0, 9).Max(k => MathF.Abs(h[k] - mean - gx * (k % 3 - 1) * r - gz * (k / 3 - 1) * r)) / wide;
            bool alongX = MathF.Abs(gx) > MathF.Abs(gz);
            float along = alongX ? gx : gz, across = MathF.Abs(alongX ? gz : gx), off = MathF.Abs(MathF.Abs(along) - grade) + across + bumps * 2f;
            if (off >= least) continue;
            Vector3 middle = c;
            if (_game.Zone.ToSunAt(middle, Math.Floor(_game.Zone.Days) + Harness.SunHour(_game.Zone, at: middle)).Y < 0.6f) continue; // (by a pole: dusk at noon)
            least = off;
            best = (c, (alongX ? Vector3.Right : Vector3.Back) * -MathF.Sign(along), MathF.Abs(along));
        }
        return best;
    }

    IEnumerable<int> RoughShot(Vector3 eye, Vector3 look, float clear, string file)
    {
        if (_args.TryGetValue("only", out string ends) && !file.EndsWith($"-{ends}.png")) yield break; // --only=out: these pictures again, and no others
        if (clear > 0f)
            foreach (long id in _game.Zone.Streamer.FloraNear(eye.Lerp(look, 0.4f), clear * 0.7f).Select(p => p.Id).ToList()) // STAGING: nothing between
            {
                _game.Zone.Planet.Felled.Add(id);
                _game.Zone.Streamer.Fell(id);
            }
        _game.FixedCamera = SkyLook(eye, look);
        foreach (int x in _drive.Wait(40)) yield return x;
        foreach (int x in Shot(file)) yield return x;
    }
}
