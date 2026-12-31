using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Poi;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Building = GalHack.Structures.Building;
using Cell = TerrainDigging.Terrain.Int3;
using N3 = System.Numerics.Vector3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

public partial class CraftLegsTest
{
    /// <summary>How far off the sleeper is with nobody near a craft, m: a place there stands solid, the land under it doesn't.</summary>
    const float FarOff = 130f;

    /// <summary>The most the world's own tick may take with one craft lying at rest out there, ms: the middle one of 240.</summary>
    const double RestTick = 2;

    static bool Case(string name) => Arg("case") is not { } only || only.Split('+').Contains(name);

    Structure Stock(string name) => TestRows.Ours(Copy(_game.Menu.Root.Blueprints.Library.Starters.FirstOrDefault(e => e.Name == name)?.Plan ?? throw new InvalidOperationException($"SET-UP MISS: no stock {name}")));

    /// <summary>
    /// A craft standing where nobody is near, no ground solid under it (--part=far, --case=middle|rock|edge|roof|fall|pilot): what it does when something there changes.
    /// </summary>
    IEnumerable<int> WithNobodyNear()
    {
        if (Case("middle")) foreach (int x in OnItsMiddle()) yield return x;
        if (Case("rock")) foreach (int x in UnderRock()) yield return x;
        if (Case("edge")) foreach (int x in OnAFloorsEdge()) yield return x;
        if (Case("fall")) foreach (int x in FallsTheSame()) yield return x;
        if (Case("pilot")) foreach (int x in FlownOff()) yield return x;
        if (Case("roof")) foreach (int x in OnARoofsCorner()) yield return x;
    }

    /// <summary>The sleeper goes to stand so far off, on dry ground, till no ground is solid at a point.</summary>
    IEnumerable<int> Away(Vector3 at, float off = FarOff)
    {
        Vector3? stand = null;
        for (int k = 0; k < 24 && stand == null; k++)
        {
            Vector3 p = at + Vector3.Back.Rotated(Vector3.Up, k * MathF.Tau / 24f) * off;
            if (Zone.Water?.LiquidAt(p.X, p.Z, out _) != true) stand = p;
        }
        if (stand is not { } from) throw new InvalidOperationException($"SET-UP MISS: no dry ground {off:F0} m from {at}");
        foreach (int x in StandAt(_game, from)) yield return x;
        for (int t = 0; t < 60 * 30 && Zone.Streamer.CollidesAt(at); t++) yield return 0;
        if (Zone.Streamer.CollidesAt(at)) throw new InvalidOperationException($"SET-UP MISS: the ground is solid at {at} with the sleeper {off:F0} m off");
    }

    /// <summary>The sleeper goes to stand there, till the ground is solid at a point near them.</summary>
    IEnumerable<int> Beside(Vector3 from, Vector3 at)
    {
        foreach (int x in StandAt(_game, from)) yield return x;
        for (int t = 0; t < 60 * 30 && !Zone.Streamer.CollidesAt(at); t++) yield return 0;
        if (!Zone.Streamer.CollidesAt(at)) throw new InvalidOperationException($"SET-UP MISS: the ground isn't solid at {at} with the sleeper {(from - at).Length():F0} m off");
    }

    /// <summary>How far a craft is off what is solid or drawn under it: the least of its feet and its hull, by the land's own faces and what stands on them, m.</summary>
    float Over(Vessel v)
    {
        float half = v.Structure.Grid.CellSize * 0.5f, least = float.PositiveInfinity;
        float Gap(N3 p, float up)
        {
            float land = p.Y - Zone.Grounds.Top(p.X, p.Z, p.Y + up);
            return Footing(v, p + N3.UnitY * up, p - N3.UnitY * 60f) is { } on ? MathF.Min(land, p.Y - on.Y) : land;
        }
        if (v.Controller?.Gear is { } gear)
            for (int i = 0; i < gear.Count; i++) least = MathF.Min(least, Gap(v.Body.WorldPoint(gear.Leg(i).Hip - N3.UnitY * gear.Reach(i)), 0.5f));
        foreach (Int3 c in v.Structure.Blocks().Where(b => v.Structure.TypeOf(b.block).Function != "gear").SelectMany(b => v.Structure.CellsOf(b.pos, b.block)))
            least = MathF.Min(least, Gap(v.Body.WorldPoint(StructureBridge.CellCenter(v.Structure, c) - N3.UnitY * half), 0.5f));
        return least;
    }

    static string Lies(Vessel v, float from) => $"{(v.Controller is { Frozen: true } ? "at rest" : "AWAKE")}, {from - v.Body.WorldPosition.Y:F2} m down from where it stood";

    /// <summary>The Frigate with its legs off lies on the middle of its hull alone, the ground blown out from under the rest of it: it is at rest, and the world looks for no ground under it any more.</summary>
    IEnumerable<int> OnItsMiddle()
    {
        Structure plan = Stock("Frigate");
        foreach (Int3 leg in plan.Blocks().Where(b => plan.TypeOf(b.block).Function == "gear").Select(b => b.pos).ToList()) plan.Clear(leg);
        Vessel v = null;
        foreach (int x in Set(plan, 60f, 0f, s => v = s)) yield return x;
        foreach (int x in Play.Drive.Wait(90)) yield return x;
        foreach (int x in Away(v.Body.WorldPosition.ToGodot())) yield return x;
        var ticks = new WorldTick(this);
        foreach (int x in Play.Drive.Wait(240)) yield return x;
        string parked = ticks.Told(RestTick);
        // STAGING: its middle set down on the ground there, as its fall onto it would leave it.
        Vector3 mid = v.Body.WorldPosition.ToGodot();
        mid.Y = Zone.Grounds.Top(mid.X, mid.Z);
        v.Body.InParentPosition = (mid + Vector3.Up * (v.Body.Shape.FeetBelowOrigin - 0.01f)).ToNumerics();
        v.Binding.Teleport();
        var dug = new List<Vector3>();
        // (Then once more under each that some of it still bears: what is dug beside one doesn't always take the last of it.)
        for (int round = 0; round < 3; round++)
        foreach (Vector3 c in v.ShapeCorners().Where(c => c.Y < mid.Y + 2.5f).OrderByDescending(c => new Vector2(c.X - mid.X, c.Z - mid.Z).Length()).ToList())
        {
            float off = new Vector2(c.X - mid.X, c.Z - mid.Z).Length();
            if (off < 1f || (round == 0 ? dug.Any(d => new Vector2(c.X - d.X, c.Z - d.Z).Length() < 1f) : c.Y - Zone.Grounds.Top(c.X, c.Z, c.Y + 0.05f) > 0.1f)) continue;
            dug.Add(c);
            var ground = new N3(c.X, Zone.Grounds.Top(c.X, c.Z), c.Z);
            if (off > 4.5f) Zone.Edits.Blast(ground, 3f);
            else Zone.Edits.Dig(Cell.Floor(ground - N3.UnitY * 0.3f), MathF.Min(2f, off - 0.5f));
        }
        // A corner a metre from its middle may still stand on the knoll left there: the nearest place where only its middle does, the knoll's edge taken off where there is none.
        Vector3 Bears() => v.ShapeCorners().MaxBy(c => Zone.Grounds.Top(c.X, c.Z, c.Y + 0.05f) - c.Y);
        float Off(Vector3 c) => new Vector2(c.X - mid.X, c.Z - mid.Z).Length();
        bool Alone(Vector3 at)
        {
            mid = at with { Y = Zone.Grounds.Top(at.X, at.Z) };
            v.Body.InParentPosition = (mid + Vector3.Up * (v.Body.Shape.FeetBelowOrigin - 0.01f)).ToNumerics();
            v.Binding.Teleport();
            return v.DepthBelow() < 0f;
        }
        Vector3 knoll = mid;
        var near = (from x in Enumerable.Range(-10, 21) from z in Enumerable.Range(-10, 21) select new Vector3(x, 0f, z) * 0.1f).OrderBy(o => o.LengthSquared()).ToList();
        for (int trim = 0; trim < 6 && !near.Any(o => Alone(knoll + o)) && !Alone(knoll); trim++)
            foreach (Vector3 c in v.ShapeCorners().Where(c => Off(c) is > 0.1f and < 4f && Zone.Grounds.Top(c.X, c.Z, c.Y + 0.05f) > c.Y).ToList())
            {
                Vector3 p = c + ((c - mid) with { Y = 0f }).Normalized() * 0.3f;
                Zone.Edits.Dig(Cell.Floor(new N3(p.X, Zone.Grounds.Top(p.X, p.Z) - 0.3f, p.Z)), 0.6f);
            }
        float under = v.DepthBelow(), stands = v.Body.WorldPosition.Y - Zone.Grounds.Top(mid.X, mid.Z) - v.Body.Shape.FeetBelowOrigin;
        if (under >= 0f || stands > 0f) throw new InvalidOperationException($"SET-UP MISS: it doesn't lie on its middle alone (its nearest corner {-under:F2} m over the ground, {Off(Bears()):F1} m from its middle, which is {stands:F2} m over it)");
        float from = v.Body.WorldPosition.Y;
        foreach (int x in Play.Drive.Wait(600)) yield return x;
        ticks.Clear();
        foreach (int x in Play.Drive.Wait(240)) yield return x;
        string how = $"{Lies(v, from)}, its nearest corner {-v.DepthBelow():F2} m over the ground; the world's own tick with it parked: {parked}; ten seconds after: {ticks.Told(RestTick)}";
        GD.Print($"  (on its middle: {how})");
        Check(v.Controller is { Frozen: true } && ticks.Middle < RestTick, $"a big craft left lying on its middle, the ground blown from under the rest of it with nobody near, is at rest and takes the world no more than {RestTick:F0} ms a tick ({how})");
        Zone.Remove(v);
        foreach (int x in Play.Drive.Wait(10)) yield return x;
    }

    /// <summary>In a hollow deep under the ground, its power on and off, the floor blown away under it with nobody near: it comes down onto what is left of the floor, never up onto the land over its roof.</summary>
    IEnumerable<int> UnderRock()
    {
        var wrong = new List<string>();
        int cases = 0;
        float off = 110f;
        foreach (bool power in new[] { true, false })
        {
            Structure plan = Stock("Skiff");
            Standing stands = new(plan, new StructureVessel(plan, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);
            float reach = RoughGroundSweep.Reach(plan), wide = reach + 3f;
            Vector3 top = Play.FlatSpot(_game.Start, off, 0f, 0.35f, span: 1.2f * wide, dry: wide + 20f);
            off += 60f;
            foreach (int x in StandAt(_game, top + Vector3.Right * (wide + 8f))) yield return x;
            // STAGING: the hollow, 7 m high, its roof 8 m of ground.
            for (float x = -wide; x <= wide; x += 2.5f)
                for (float z = -wide; z <= wide; z += 2.5f)
                {
                    Zone.Edits.Blast(new N3(top.X + x, top.Y - 11.5f, top.Z + z), 3.5f);
                    yield return 0;
                }
            Func<float, float, float> floor = (x, z) => Zone.Grounds.Top(x, z, top.Y - 11.5f);
            var on = Underfoot.Ground(Zone) with { Foot = floor, Quick = floor, Top = floor, Solid = null };
            float y = stands.Height(on, Basis.Identity, top.X, top.Z);
            Vessel v = Vessel.Spawn(Zone, plan, new N3(top.X, y, top.Z), 0f, landed: true);
            Fuel(v);
            v.PowerOn = power;
            foreach (int x in Play.Drive.Wait(120)) yield return x;
            string who = $"the Skiff, its power {(power ? "on" : "off")}, {top.Y - v.Body.WorldPosition.Y:F1} m under the land";
            if (v.Controller is not { Frozen: true } || Over(v) > Clear || Zone.Grounds.Face(top.X, top.Z) < top.Y - 1f) { wrong.Add($"SET-UP MISS: {who}: it doesn't stand in a hollow ({Over(v):F2} m over its floor)"); continue; }
            foreach (int x in Away(v.Body.WorldPosition.ToGodot())) yield return x;
            float from = v.Body.WorldPosition.Y;
            foreach (int x in Holed(v, 3f)) yield return x;
            float opened = Over(v);
            foreach (int x in Play.Drive.Wait(420)) yield return x;
            float left = Over(v);
            string how = $"{who}: its floor blown {opened:F1} m from under it, 7 s on {Lies(v, from)}, {left:F2} m over what is left";
            // Somebody comes up to it.
            foreach (int x in StandAt(_game, top + Vector3.Right * (wide + 8f))) yield return x;
            foreach (int x in Play.Drive.Wait(300)) yield return x;
            how += $"; somebody come: {Lies(v, from)}, {Over(v):F2} m over it";
            GD.Print($"  ({how})");
            cases++;
            if (opened < 1f) wrong.Add($"SET-UP MISS: {how}");
            else if (left > Clear || v.Body.WorldPosition.Y > from + 0.1f || Over(v) > Clear || v.Controller is not { Frozen: true }) wrong.Add(how);
            Zone.Remove(v);
            foreach (int x in Play.Drive.Wait(10)) yield return x;
        }
        Check(cases > 0 && wrong.Count == 0, $"the floor of a hollow blown from under a craft with nobody near, it comes down onto what is left of it, never up onto the land over it ({cases} so{string.Concat(wrong.Select(w => "; not: " + w))})");
    }

    /// <summary>The ground taken from under all of a craft with nobody near, its feet and its hull: spheres so wide on the highest land at or under it.</summary>
    IEnumerable<int> Holed(Vessel v, float radius)
    {
        float half = v.Structure.Grid.CellSize * 0.5f;
        var at = new List<N3>();
        void Under(N3 p)
        {
            if (!at.Any(q => new Vector2(q.X - p.X, q.Z - p.Z).Length() < radius * 0.7f)) at.Add(p with { Y = Zone.Grounds.Top(p.X, p.Z, p.Y + 0.5f) });
        }
        if (v.Controller?.Gear is { } gear) for (int i = 0; i < gear.Count; i++) Under(v.Body.WorldPoint(gear.Leg(i).Hip - N3.UnitY * gear.Reach(i)));
        foreach (Int3 c in v.Structure.Blocks().SelectMany(b => v.Structure.CellsOf(b.pos, b.block))) Under(v.Body.WorldPoint(StructureBridge.CellCenter(v.Structure, c) - N3.UnitY * half));
        foreach (N3 p in at) Zone.Edits.Blast(p, radius);
        yield break;
    }

    /// <summary>
    /// Some of its feet on a floor that is solid whoever is near, the others on open land that isn't with nobody there: something changes beside it, no foot's ground with it, and it stands as it stood.
    /// </summary>
    IEnumerable<int> OnAFloorsEdge()
    {
        var wrong = new List<string>();
        int cases = 0;
        float off = 240f;
        foreach (bool power in new[] { true, false })
        {
            Structure plan = Stock("Shuttle");
            Standing stands = new(plan, new StructureVessel(plan, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);
            float reach = RoughGroundSweep.Reach(plan);
            var s = new Structure(Zone.Data.Catalogue) { Name = "Yard" };
            float cell = s.Grid.CellSize;
            int n = Mathf.CeilToInt((reach + 2f) / cell);
            // (On rough land its feet beside the floor may have no ground within their reach: of a dozen spots the one with the least of a drop from the floor to them.)
            float Drop(Vector3 p) => Enumerable.Range(0, (n + 1) * (2 * n + 1)).Max(i => Zone.Grounds.Face(p.X - i / (2 * n + 1) * cell, p.Z + (i % (2 * n + 1) - n) * cell))
                - stands.Legs.Where(l => l.Hip.X > 0f).Min(l => Zone.Grounds.Face(p.X + l.Hip.X, p.Z + l.Hip.Z));
            Vector3 flat = Enumerable.Range(0, 12).Select(k => Play.FlatSpot(_game.Start, off + 20f * k, 0f, 0.35f, span: 1.2f * reach)).MinBy(Drop);
            off += 300f;
            foreach (int x in Beside(flat + Vector3.Right * (reach + 8f), flat)) yield return x;
            Playthrough.Clearing(Zone, flat, reach + 8f);
            // STAGING: a floor of plates under its half to one side, its top a hand's breadth over the highest ground there.
            for (int x = -n; x < 0; x++) for (int z = -n; z <= n; z++) s.Set(new Int3(x, 0, z), Building.Make(s, Zone.Data.Catalogue.Type("iron-plated")));
            s.Set(new Int3(-n, 1, 0), Building.Make(s, Zone.Data.Catalogue.CoreType));
            float high = float.MinValue;
            for (int x = -n; x <= 0; x++) for (int z = -n; z <= n; z++) high = MathF.Max(high, Zone.Grounds.Face(flat.X + x * cell, flat.Z + z * cell));
            Vessel yard = Vessel.SpawnBase(Zone, TestRows.Ours(s), new N3(flat.X, high + 0.1f - cell * 0.5f, flat.Z), 0f);
            float top = yard.Body.WorldPoint(StructureBridge.CellCenter(s, new Int3(-1, 0, 0)) + N3.UnitY * (cell * 0.5f)).Y, edge = yard.Body.WorldPoint(StructureBridge.CellCenter(s, new Int3(-1, 0, 0)) + N3.UnitX * (cell * 0.5f)).X;
            Func<float, float, float> floor = (x, z) => x < edge ? MathF.Max(top, Zone.Grounds.Face(x, z)) : Zone.Grounds.Face(x, z);
            var on = Underfoot.Ground(Zone) with { Foot = floor, Quick = floor, Top = floor, Solid = null };
            Vessel v = Vessel.Spawn(Zone, plan, new N3(flat.X, stands.Height(on, Basis.Identity, flat.X, flat.Z), flat.Z), 0f, landed: true);
            Fuel(v);
            v.PowerOn = power;
            foreach (int x in Play.Drive.Wait(120)) yield return x;
            List<Foot> feet = Feet(v);
            List<N3> soles = stands.Legs.Select(l => v.Body.WorldPoint(l.Hip)).ToList();
            int onIt = soles.Count(p => p.X < edge);
            string who = $"the Shuttle, its power {(power ? "on" : "off")}, {onIt} of {feet.Count} feet on the floor";
            bool set = v.Controller is { Frozen: true } && onIt > 0 && onIt < feet.Count && feet.All(f => f.Ground is { } g && g < f.Length + Clear);
            foreach (int x in Away(v.Body.WorldPosition.ToGodot())) yield return x;
            var was = (At: v.Body.WorldPosition, Turned: v.Body.WorldRotation);
            // A shot that lands beside it: past its feet, on the land's side, near enough to its middle to be told of.
            List<float> before = soles.Select(p => Zone.Grounds.Face(p.X, p.Z)).ToList();
            Vector3? hole = null;
            for (float d = 0f; d < reach + 4f && hole == null; d += 0.5f)
                for (int k = 0; k < 16 && hole == null; k++)
                {
                    N3 p = v.Body.WorldPosition + new N3(MathF.Cos(k * MathF.Tau / 16f) * d, 0f, MathF.Sin(k * MathF.Tau / 16f) * d);
                    if (p.X > edge + 1.8f && soles.All(q => new Vector2(q.X - p.X, q.Z - p.Z).Length() > 2.8f)) hole = new Vector3(p.X, Zone.Grounds.Face(p.X, p.Z), p.Z);
                }
            if (!set || hole is not { } hit) { wrong.Add($"SET-UP MISS: {who}: {(set ? "no room for a hole beside its feet" : $"it doesn't stand there ({Said(feet)})")}"); continue; }
            bool woke = false;
            Zone.Edits.Blast(hit.ToNumerics(), 1.8f);
            float most = 0f;
            for (int t = 0; t < 420; t++)
            {
                yield return 0;
                woke |= v.Controller is { Frozen: false };
                most = MathF.Max(most, (v.Body.WorldPosition - was.At).Length());
            }
            float dug = soles.Select((p, i) => MathF.Abs(Zone.Grounds.Face(p.X, p.Z) - before[i])).Max();
            float legs = v.Controller.Gear.Extension;
            string how = $"{who}, a shot's hole {new Vector2(hit.X - was.At.X, hit.Z - was.At.Z).Length():F1} m from its middle: {(woke ? "it woke, " : "")}went {most:F2} m at the most; 7 s on {Lies(v, was.At.Y)}, its legs {legs * 100f:F0}% out";
            bool stood = most < 0.05f && v.Controller is { Frozen: true };
            foreach (int x in StandAt(_game, flat + Vector3.Right * (reach + 8f))) yield return x;
            foreach (int x in Play.Drive.Wait(300)) yield return x;
            float went = (v.Body.WorldPosition - was.At).Length();
            how += $"; somebody come: {Lies(v, was.At.Y)}, {went:F2} m from where it stood, {Over(v):F2} m over what is under it";
            GD.Print($"  ({how})");
            cases++;
            if (dug > 0.05f) wrong.Add($"SET-UP MISS: the ground under a foot went {dug:F2} m: {how}");
            else if (!stood || went > 0.05f || Over(v) > Clear || v.Controller is not { Frozen: true }) wrong.Add(how);
            Zone.Remove(v);
            Zone.Remove(yard);
            foreach (int x in Play.Drive.Wait(10)) yield return x;
        }
        Check(cases > 0 && wrong.Count == 0, $"a craft half on a floor and half on open land, nobody near, stands as it stood when a shot lands beside it ({cases} so{string.Concat(wrong.Select(w => "; not: " + w))})");
    }

    /// <summary>The ground blown out from under a craft, its power on and off: it falls as far and takes as much harm with nobody near as with the sleeper beside the hole.</summary>
    IEnumerable<int> FallsTheSame()
    {
        var wrong = new List<string>();
        int cases = 0;
        float off = 380f;
        foreach (bool power in new[] { true, false })
        {
            var fell = new List<(float Struck, float Harm, float Worth, int Lost, bool Rests, List<float> Down)>();
            foreach (bool near in new[] { true, false })
            {
                Structure plan = Stock("Shuttle");
                float reach = RoughGroundSweep.Reach(plan);
                Vector3 flat = FlatFor(plan, off);
                off += 60f;
                foreach (int x in Beside(flat + Vector3.Right * (reach + 14f), flat)) yield return x;
                Playthrough.Clearing(Zone, flat, reach + 14f);
                Vessel v = Vessel.Spawn(Zone, plan, new N3(flat.X, Stood(plan, flat, 0f), flat.Z), 0f, landed: true);
                Fuel(v);
                v.PowerOn = power;
                foreach (int x in Play.Drive.Wait(90)) yield return x;
                if (v.Controller is not { Frozen: true }) { wrong.Add("SET-UP MISS: the Shuttle isn't at rest"); continue; }
                if (!near) foreach (int x in Away(v.Body.WorldPosition.ToGodot())) yield return x;
                float from = v.Body.WorldPosition.Y, struck = 0f, fall = 0f, harm = v.Body.Damage, mass = v.Body.Mass;
                int blocks = v.Structure.BlockCount;
                void Struck(ImpactInfo i) { if (i.Body == v.Body && i.Speed > struck) (struck, fall) = (i.Speed, from - v.Body.WorldPosition.Y); }
                Zone.Physics.Impact += Struck;
                // STAGING: a pit some eight metres deep under all of it, all at once, its floor as level as bursts make one.
                N3 mid = v.Body.WorldPosition with { Y = v.Body.WorldPosition.Y - v.Body.Shape.FeetBelowOrigin };
                foreach (float down in new[] { 1f, 5f })
                    for (float x = -reach; x <= reach; x += 2f)
                        for (float z = -reach; z <= reach; z += 2f) Zone.Edits.Blast(mid + new N3(x, -down, z), 4f);
                var depths = new List<float>(); // how far it is down, tick by tick, till a foot meets what is left
                bool meets = false;
                for (int t = 0, still = 0; t < 900 && still < 180; t++)
                {
                    yield return 0;
                    float fallen = from - v.Body.WorldPosition.Y;
                    meets |= struck > 0f || fallen > 0.5f && v.Controller?.Gear is { } gear && Enumerable.Range(0, gear.Count).Any(gear.Touching);
                    if (!meets) depths.Add(fallen);
                    still = v.Controller is { Frozen: true } ? still + 1 : 0;
                }
                Zone.Physics.Impact -= Struck;
                float free = MathF.Sqrt(2f * Zone.Physics.Zone.Strength * fall), worth = Impacts.Damage(mass, struck, Zone.Physics.Rules.Contacts, v.Body.Kind);
                fell.Add((struck, v.Body.Damage - harm, worth, blocks - v.Structure.BlockCount, v.Controller is { Frozen: true } && Over(v) < Clear, depths));
                GD.Print($"  (the Shuttle, its power {(power ? "on" : "off")}, {(near ? "the sleeper beside the hole" : "nobody near")}: struck at {struck:F1} m/s after {fall:F1} m ({free:F1} for a stone), {v.Body.Damage - harm:F2} hull points ({worth:F2} by the one rule) and {blocks - v.Structure.BlockCount} blocks lost, {Lies(v, from)}, {Over(v):F2} m over what is left)");
                Zone.Remove(v);
                foreach (int x in Play.Drive.Wait(10)) yield return x;
            }
            if (fell.Count < 2) continue;
            cases++;
            var (a, b) = (fell[0], fell[1]);
            // (No two pits are alike: one's floor meets a foot a tick or two sooner, and the flight assist brakes from there on. So the falls are held together till a foot meets the floor,
            // and are a stone's; each blow then does the harm its own speed is worth.)
            int both = Math.Min(a.Down.Count, b.Down.Count);
            float apart = Enumerable.Range(0, both).Select(n => MathF.Abs(a.Down[n] - b.Down[n])).DefaultIfEmpty(float.NaN).Max();
            float OfAStone(List<float> d) => d.Count < 2 ? 0f : (d[^1] - d[^2]) * Engine.PhysicsTicksPerSecond / MathF.Sqrt(2f * Zone.Physics.Zone.Strength * d[^1]);
            float slow = MathF.Min(OfAStone(a.Down), OfAStone(b.Down));
            GD.Print($"  (its power {(power ? "on" : "off")}: {both} ticks and {(both > 0 ? a.Down[both - 1] : 0f):F2} m of both falls before a foot met what is left, {apart * 100f:F2} cm apart at the most, at {slow:F3} of a stone's speed by then)");
            if (!a.Rests || !b.Rests || a.Struck < 8f || b.Struck < 8f || both < 45 || !(apart < 0.02f) || MathF.Abs(slow - 1f) > 0.03f || MathF.Abs(a.Harm / a.Worth - 1f) > 0.15f || MathF.Abs(b.Harm / b.Worth - 1f) > 0.15f)
                wrong.Add($"its power {(power ? "on" : "off")}, {apart * 100f:F1} cm apart in {both} ticks of the fall, {slow:F2} of a stone's speed, struck at {a.Struck:F1} m/s for {a.Harm:F2} hull points ({a.Worth:F2} by the one rule) and {a.Lost} blocks with somebody there and {b.Struck:F1}, {b.Harm:F2} ({b.Worth:F2}) and {b.Lost} with nobody{(a.Rests && b.Rests ? "" : $", and is at rest on the ground {(a.Rests ? "only with somebody there" : b.Rests ? "only with nobody there" : "with neither")}")}");
        }
        Check(cases > 0 && wrong.Count == 0, $"the ground blown out from under a craft, it falls onto what is left and is harmed as much with nobody near as with somebody there ({cases} so{string.Concat(wrong.Select(w => "; not: " + w))})");
    }

    /// <summary>Its ground not solid, something has just changed beside it, and a pilot is put at its controls and throttles up: it lifts off as soon as one on solid ground does.</summary>
    IEnumerable<int> FlownOff()
    {
        var took = new List<int>();
        float off = 620f;
        foreach (bool near in new[] { true, false })
        {
            Structure plan = Stock("Shuttle");
            float reach = RoughGroundSweep.Reach(plan);
            Vector3 flat = FlatFor(plan, off);
            off += 60f;
            foreach (int x in Beside(flat + Vector3.Right * (reach + 8f), flat)) yield return x;
            Playthrough.Clearing(Zone, flat, reach + 8f);
            Vessel v = Vessel.Spawn(Zone, plan, new N3(flat.X, Stood(plan, flat, 0f), flat.Z), 0f, landed: true);
            Fuel(v);
            v.PowerOn = true;
            foreach (int x in Play.Drive.Wait(90)) yield return x;
            if (!near) foreach (int x in Away(v.Body.WorldPosition.ToGodot())) yield return x;
            var at = Region.Around(v.Body.WorldPosition, 0.5f);
            Zone.Physics.NotifyChanged(at); // (what a block lost off it does)
            foreach (int x in Play.Drive.Wait(30)) yield return x;
            float from = v.Body.WorldPosition.Y;
            bool solid = Zone.Streamer.CollidesAt(v.Body.WorldPosition.ToGodot());
            if (solid != near) throw new InvalidOperationException($"SET-UP MISS: the ground is {(solid ? "" : "not ")}solid under it");
            _game.Survivor.Sit(v);
            Play.Drive.Controls.Hold(Key.Space);
            int up = -1;
            for (int t = 1; t < 600 && up < 0; t++)
            {
                yield return 0;
                if (v.Body.WorldPosition.Y > from + 1f) up = t;
            }
            Play.Drive.Controls.Hold(Key.Space, false);
            took.Add(up);
            _game.Survivor.StandUp();
            foreach (int x in StandAt(_game, flat + Vector3.Right * (reach + 30f))) yield return x;
            Zone.Remove(v);
            foreach (int x in Play.Drive.Wait(10)) yield return x;
        }
        Check(took.All(t => t > 0) && took[1] <= took[0] + 6, $"a craft whose ground isn't solid lifts off for its pilot as soon as one on solid ground ({took[1]} ticks to a metre up, {took[0]} on solid ground)");
    }

    /// <summary>On a place's roof with nobody near, its power on and off, the roof shot away under one of its feet: it lies on what is left of the roof, never dropped through the building.</summary>
    IEnumerable<int> OnARoofsCorner()
    {
        var wrong = new List<string>();
        int cases = 0;
        string name = null;
        Vector3 roof = default;
        float y = 0f;
        // Where the rule it stands by has every foot of it down on a roof, asked of what is solid there.
        Structure one = Stock("Skiff");
        Standing stands = new(one, new StructureVessel(one, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);
        float? Fits(Vector3 over)
        {
            float Solid(float x, float z) => Zone.Physics.Query.Ray(new N3(x, over.Y + 5f, z), new N3(x, over.Y - 60f, z), Layers.GearMask, null, out RayHit hit) ? hit.Point.Y : float.NegativeInfinity;
            var on = Underfoot.Ground(Zone) with { Foot = Solid, Quick = Solid, Top = Solid, Solid = null };
            if (stands.On(on, Basis.Identity, over.X, over.Z) is not (float high, < 0.05f)) return null;
            y = high;
            return Solid(over.X, over.Z);
        }
        IEnumerable<int> Roof() => LevelRoof.Find(_game, Fits, p => Away(p, 120f), (_, top, called) => (name, roof) = (called, top));
        foreach (int x in Roof()) yield return x;
        foreach (bool power in new[] { false, true })
        {
            Structure plan = Stock("Skiff");
            Vessel v = Vessel.Spawn(Zone, plan, new N3(roof.X, y, roof.Z), 0f, landed: true);
            Fuel(v);
            v.PowerOn = power;
            foreach (int x in Play.Drive.Wait(120)) yield return x;
            float from = y; // (where it was put: on the roof)
            if (v.Controller is not { Frozen: true } || MathF.Abs(v.Body.WorldPosition.Y - from) > Clear) { wrong.Add($"the Skiff put on {name} doesn't stand there ({Lies(v, from)}, {Over(v):F2} m over what is under it)"); Zone.Remove(v); continue; }
            // The foot furthest out: the place's own blocks under it hurt, nothing of the craft, till they are gone.
            N3 foot = stands.Legs.Count > 0 ? v.Body.WorldPoint(stands.Legs.MaxBy(l => new Vector2(l.Hip.X, l.Hip.Z).Length()).Hip) : v.ShapeCorners().MinBy(c => c.Y).ToNumerics();
            foot.Y = roof.Y;
            int shots = 0;
            bool Gone() => LevelRoof.Under(Zone, new Vector3(foot.X, roof.Y + 0.3f, foot.Z), 0.2f, 5f, Layers.World) is not { } under || under.Y < roof.Y - 0.5f;
            for (; shots < 40 && !Gone(); shots++)
            {
                Zone.Places.Blast(Zone.Blast(foot - N3.UnitY * 0.2f, 1.6f, 2000f));
                foreach (int x in Play.Drive.Wait(3)) yield return x;
            }
            float low = 0f;
            for (int t = 0; t < 600; t++)
            {
                yield return 0;
                low = MathF.Max(low, from - v.Body.WorldPosition.Y);
            }
            foreach (int x in Snap(v, $"far-roof-{(power ? "on" : "off")}", near: false, wide: true, face: roof)) yield return x;
            string how = $"the Skiff on {name}, {roof.Y - Zone.Grounds.Face(roof.X, roof.Z):F1} m up, its power {(power ? "on" : "off")}, {shots} blasts under a foot: {Lies(v, from)} ({low:F2} at the most), {Over(v):F2} m over what is under it";
            GD.Print($"  ({how})");
            cases++;
            if (!Gone()) wrong.Add($"SET-UP MISS: the roof is still there: {how}");
            else if (low > 1.5f || Over(v) > Clear || v.Controller is not { Frozen: true }) wrong.Add(how);
            Zone.Remove(v);
            foreach (int x in Play.Drive.Wait(10)) yield return x;
            // The next one stands on a roof nothing has touched.
            if (!power) foreach (int x in Roof()) yield return x;
        }
        Check(cases > 0 && wrong.Count == 0, $"the roof shot away under a foot of a craft standing on it with nobody near, it lies on what is left of the roof ({cases} so{string.Concat(wrong.Select(w => "; not: " + w))})");
    }
}
