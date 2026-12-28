using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Terrain;
using Godot;
using PlanetSurface.Fx;
using PlanetSurface.Terrain;
using Slice.Game;
using Slice.Places;
using Slice.Player;
using Slice.Surface;
using TerrainDigging.Terrain;
using Wildlife;
using N = System.Numerics;
using TInt3 = TerrainDigging.Terrain.Int3;
using Int3 = GalHack.Structures.Int3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Vessels;

/// <summary>
/// A vessel's working parts at work (drills, mining lasers, harvesters; slice.json "working"), run from the chair bar: each works a
/// pulse every tool.digInterval, by how far it has spun up and the share of its draw the bank gives, along its front from its working
/// face out to its reach. Digging wears the ground as the hand tools do, its ore into core storage, and harms the blocks it meets, its
/// own craft's among them (owner, 22 Dec: "Shots should hit any blocks in the way, ours included no exception"): slowly, for tools aren't
/// weapons. Every
/// part kills the living and wears plants; a harvester, and less well a mining laser, consumes them where they are, what they give (a
/// body's things, a tree's wood, a plant's biomass) into core storage; a drill takes nothing of them. A harvester mows all its width
/// wide. A mining laser in its other mode mends the block it meets, paid from core storage.
/// </summary>
public sealed class StructureWork
{
    readonly Vessel _v;
    GroundWork _ground;
    Mending _mending;
    float _cooldown;

    /// <summary>What its parts have put in core storage, by item id (tests and stats).</summary>
    public readonly SortedDictionary<string, int> Gathered = new(StringComparer.Ordinal);
    /// <summary>Cells dug out, hit points mended, plants felled and bodies taken (tests).</summary>
    public int Dug, Felled, Taken;
    public float Mended, Harmed;
    /// <summary>What its parts have earned of an item and not yet put in core storage: a fraction carried to the next bite (tests).</summary>
    public double Owed(string id) => _ground?.Owed(id) ?? 0.0;

    public StructureWork(Vessel v) => _v = v;

    public const string Wood = "wood", Biomass = SleeperTool.Biomass;

    SurfaceZone Zone => _v.Zone;
    Structure S => _v.Structure;

    /// <summary>
    /// One tick of the parts the bar runs (<paramref name="running"/>: anchor and type, held with power): their beams show, and on a
    /// pulse each works by its spin (a part with nothing to spin, at once) and the share of power it gets.
    /// </summary>
    public void Tick(Slice.Player.Sleeper pilot, Slice.Arms.ArmsHost arms, float dt, IReadOnlyList<(Int3 At, BlockType Type)> running)
    {
        _cooldown -= dt;
        bool pulse = _cooldown <= 0f;
        if (pulse)
        {
            _cooldown = Zone.Data.Rules.Tool.DigInterval;
            _struck.Clear();
        }
        foreach (var (at, t) in running)
        {
            if (!S.TryGet(at, out Block b) || !Zone.Data.Rules.Working.TryGetValue(t.Id, out SliceRules.WorkingPart part)) continue;
            float speed = S.SpoolAt(at) is Spooling sp ? sp.Speed : 1f, share = speed * (float)_v.Power.Supply;
            bool repair = b.Alt && part.Repair > 0, mow = part.Work == "mow";
            float seconds = share * Zone.Data.Rules.Tool.DigInterval;
            if (!pulse && !part.Beam) continue; // (a beam is laid every tick; the rest only look on a pulse)
            if (pulse && share > 0f && mow) MowAround(pilot, at, b, part, seconds);
            object past = mow ? _v : _v.Bar.MountOf(at); // (its own block; a harvester cuts no blocks, and its rays go on past the hull ahead of its blades)
            foreach (var (from, dir) in Faces(at, b, t, part))
            {
                ShotHit hit = default;
                bool met = arms.Sweep(from.ToNumerics(), (from + dir * part.Reach).ToNumerics(), past, pilot?.Id ?? 0, 0f, part.Beam ? ShieldsPassed.None : ShieldsPassed.All, out hit); // (a beam stops at a shield bubble; a drill's head goes in)
                Vector3 end = met ? hit.Point.ToGodot() : from + dir * part.Reach;
                if (part.Beam) arms.Flashes.Beam(() => Face(at, t), end, (_v, at), repair ? RepairBeam : MineBeam);
                if (pulse && share > 0f) Work(pilot, part, repair, from, dir, met ? hit : default, seconds);
            }
        }
    }

    static readonly Color MineBeam = new(0.79f, 0.64f, 1f), RepairBeam = new(0.35f, 1f, 0.5f);

    /// <summary>
    /// Where a part works from, world, and which way: the middle of its working face (-z), or where the line of the lens its look names crosses that face; a harvester a grid over its front, a ray a
    /// cell across and at most every half metre from its blades down to a quarter metre over the ground, so nothing walking under it is missed.
    /// </summary>
    IEnumerable<(Vector3 From, Vector3 Dir)> Faces(Int3 at, Block b, BlockType t, SliceRules.WorkingPart part)
    {
        if (Muzzle(at, b) is var (muzzle, aimed))
        {
            yield return (muzzle, aimed);
            yield break;
        }
        float cell = S.Grid.CellSize;
        BlockType look = S.LookOf(b);
        N.Vector3 face = look.BeamFace ?? new N.Vector3(0f, 0f, -0.5f);
        Vector3 back = _v.ToWorld(S.PointOf(at, b, look.Lens ?? N.Vector3.Zero) * cell), mid = _v.ToWorld(S.PointOf(at, b, face) * cell);
        Vector3 dir = (mid - back).Normalized();
        bool mow = part.Work == "mow";
        int across = mow ? Math.Max(1, t.Size.X) : 1;
        float drop = mow ? mid.Y - Zone.Grounds.Natural(mid.X, mid.Z) - RowGap * 0.5f : 0f;
        int down = Math.Clamp((int)MathF.Ceiling(drop / RowGap), 0, MaxRows + (int)(t.Size.Y * cell * 0.5f / RowGap)); // (from its middle)
        float gap = down > 0 ? MathF.Min(RowGap, drop / down) : 0f;
        for (int i = 0; i < across; i++)
        {
            float x = across == 1 ? 0f : -0.5f + (i + 0.5f) / across;
            Vector3 from = _v.ToWorld(S.PointOf(at, b, face + N.Vector3.UnitX * x) * cell);
            for (int k = 0; k <= down; k++) yield return (from + Vector3.Down * (k * gap), dir);
        }
    }

    /// <summary>A harvester's rays under its blades, whatever its height: half a metre apart, at most six rows down (3 m: a person under a hover rig).</summary>
    const float RowGap = 0.5f;
    const int MaxRows = 6;

    /// <summary>The living and the plants struck this pulse: each takes a part's harm or wear once a pulse, however many of its rays meet them.</summary>
    readonly HashSet<object> _struck = new();

    /// <summary>
    /// An aimed part's muzzle and the way it points, world (the mining and salvage turret's: its barrels' end, half its footprint out
    /// from its pivot along its aim), or null for a part that doesn't aim.
    /// </summary>
    (Vector3 From, Vector3 Dir)? Muzzle(Int3 at, in Block b)
    {
        if (S.AimOf(at) is not var (yaw, pitch) || Aiming.Of(S.LookOf(b)) is not Aiming aim) return null;
        float cell = S.Grid.CellSize;
        var (pivot, dir) = Arcs.Line(S, at, b, aim, yaw, pitch);
        N.Vector3 end = pivot + dir * (0.5f * S.TypeOf(b).Size.Z);
        Vector3 from = _v.ToWorld(end * cell);
        return (from, (_v.ToWorld((end + dir) * cell) - from).Normalized());
    }

    /// <summary>
    /// Where a part's beam starts now, world, every rendered frame: the lens its look names (<see cref="BlockType.Lens"/>), so it leaves the lens between the prongs
    /// in every style and at every size; an aimed part's muzzle; else the middle of its working face.
    /// </summary>
    Vector3 Face(Int3 at, BlockType t) =>
        !S.TryGet(at, out Block b) ? Vector3.Zero : Muzzle(at, b)?.From ?? _v.ToWorld(S.PointOf(at, b, S.LookOf(b).Lens ?? new N.Vector3(0f, 0f, -0.5f)) * S.Grid.CellSize);

    /// <summary>One pulse of one ray of a part: <paramref name="seconds"/> of its work, at the share it gets, into what it met first.</summary>
    void Work(Slice.Player.Sleeper by, SliceRules.WorkingPart part, bool repair, Vector3 from, Vector3 dir, ShotHit hit, float seconds)
    {
        bool mow = part.Work == "mow";
        float reach = hit.Kind == HitKind.Nothing ? part.Reach : hit.Distance;
        if (repair)
        {
            if (hit.Kind == HitKind.Block) Mend(part, hit, seconds);
            return;
        }
        // What it kills it consumes as well as its part does (owner, 12 Dec: harvesters "kill and consume people and wildlife", a mining
        // laser too "but not as effective"; a drill consumes nothing): a body lying in its way, or a plant nearer than what it met (a
        // harvester's own sweep takes those round it).
        bool eats = part.Consume > 0f;
        if (eats && Carcass.Along(Zone, from, dir, hit.Kind == HitKind.Ground ? reach + Carcass.Sunk : reach) is { } body) // (one lying on a slope sinks into it)
        {
            Consume(body, part.Consume);
            return;
        }
        if (!mow && Zone.Look(from, dir, part.Reach, Mask.Plants, out LookHit ph) && ph.Thing is TerrainStreamer.PlantSighting plant && !Zone.Gone(plant.Id)
            && ph.Distance <= reach + (hit.Kind == HitKind.Ground ? Zone.Crown(plant) : 0f)) // (its trunk or crown is what it met: their colliders stand before its stem)
        {
            Mow(plant, (eats ? part.Wear * part.Consume : part.Harm) * seconds, ph.Point.Y - plant.Root.Y, part.Consume, dir);
            return;
        }
        float harm = part.Harm * seconds, living = eats ? harm * part.Consume : harm;
        switch (hit.Kind)
        {
            case HitKind.Creature or HitKind.Person when !_struck.Add(hit.Thing):
                return;
            case HitKind.Creature when hit.Thing is Creature { Dead: false } c:
                Hurt(c, by, living, hit.Point.ToGodot());
                return;
            case HitKind.Person when hit.Thing is Town.Person { Dead: false } p:
                p.Town.Struck(p, living, DamageClass.Kinetic, by);
                Harmed += living;
                Zone.Dust.Puff(hit.Point.ToGodot(), Flesh, 0.5f);
                return;
            case HitKind.Block when !mow && hit.Thing is Vessel v && v.Structure.TryGetBlock(new Int3(hit.CellX, hit.CellY, hit.CellZ), out Int3 anchor, out Block block):
                float worn = Pace(part) * seconds * Bites(part, v.Structure.StatsOf(block), seconds);
                v.Hits.Shot(anchor, hit.Point, hit.Normal, worn, part.Bite > 0f ? DamageType.Kinetic : DamageType.Energy, wear: true);
                Harmed += worn;
                // What a laser works off a block that isn't ours, a wreck's or a stranger's, goes to core storage, as the Sleeper tool's to the bag: all its components, as its hit points go.
                float whole = v.Structure.StatsOf(block).MaxHp, dealt = MathF.Min(block.Hp, worn);
                if (part.Consume <= 0f || v.Structure.Claim.Ours || whole <= 0f || dealt <= 0f) return;
                _ground ??= new GroundWork(() => Zone);
                foreach (var (id, n) in GalHack.Items.Bridge.BuildingBridge.BillOf(Zone.Data.Items, v.Structure, block)) _ground.Earn(id, n * dealt / whole, Give);
                return;
            case HitKind.Shield when hit.Thing is Vessel sv && sv.Power.BubbleAt(new Int3(hit.CellX, hit.CellY, hit.CellZ)) is { } shell:
                float drained = Pace(part) * seconds; // (as off a block, with no armour to get through)
                sv.Hits.Absorb(shell, drained, hit.Point);
                Harmed += drained;
                return;
            case HitKind.Ground when !mow && hit.Thing is GodotObject solid && Building(part, solid, hit, seconds):
                return;
            case HitKind.Ground when !mow:
                Dig(part, from, dir, hit.Distance + 1f, seconds); // the ground's cells where it met it (never through a wall to the ground past it)
                return;
        }
    }

    /// <summary>
    /// A place's block, door or dressing, a ruin or a wrecked vehicle met by a digging part (<see cref="Slice.Places.PoiPlaces.WornBy"/>): worn at every
    /// tool's one pace, what a laser takes apart into core storage; a drill keeps nothing. False if it is none of these.
    /// </summary>
    bool Building(SliceRules.WorkingPart part, GodotObject solid, ShotHit hit, float seconds)
    {
        float worn = Pace(part) * seconds;
        _ground ??= new GroundWork(() => Zone);
        if (!Zone.Places.WornBy(solid, hit.Point.ToGodot(), hit.Normal.ToGodot(), hit.CellX, worn, (id, n) =>
            {
                if (part.Consume > 0f && Zone.Data.Items.Has(id)) _ground.Earn(id, n, Give);
            })) return false;
        Harmed += worn;
        Zone.Dust.Puff(hit.Point.ToGodot(), Zone.Grit(hit.Point.ToGodot()), 0.4f);
        return true;
    }

    /// <summary>
    /// Hit points a second a part works off a block, whoever's it is, our own too, or a shield: slowly, by the one pace of every tool (owner, 23 Dec:
    /// tools "damage blocks as side effect of what they are, they aren't weapons").
    /// </summary>
    float Pace(SliceRules.WorkingPart part) => Zone.Data.Rules.Tool.Lightning.BlockPerSecond * part.Shot;

    /// <summary>
    /// The share of a pulse that gets into a block: all of a laser's, which cuts through armour as the Sleeper tool does; of a drill's
    /// turning bit (<see cref="SliceRules.WorkingPart.Bite"/>) what a shot as strong would do past the block's armour and resistance
    /// (owner, 23 Dec: "Drill should obey armour"), so one short of power, its pulses weaker, may get into it not at all.
    /// </summary>
    float Bites(SliceRules.WorkingPart part, in BlockStats stats, float seconds)
    {
        if (part.Bite <= 0f) return 1f;
        float bite = part.Bite * seconds / Zone.Data.Rules.Tool.DigInterval;
        return bite > 0f ? Damage.Effective(stats, DamageType.Kinetic, bite) / bite : 0f;
    }

    static readonly Color Flesh = new(0.55f, 0.08f, 0.06f, 0.85f);

    /// <summary>A mining laser in its other mode: the block it meets mended, paid from core storage.</summary>
    void Mend(SliceRules.WorkingPart part, ShotHit hit, float seconds)
    {
        if (hit.Thing is not Vessel v || !v.Structure.TryGetBlock(new Int3(hit.CellX, hit.CellY, hit.CellZ), out Int3 anchor, out Block b)) return;
        if (b.Hp >= v.Structure.StatsOf(b).MaxHp - 0.01f) return;
        _mending ??= new Mending(() => Zone);
        float was = b.Hp;
        if (_mending.Mend(v, anchor, b, part.Repair * seconds, new[] { _v.Storage }, out _) != null)
            Mended += (v.Structure.TryGet(anchor, out Block now) ? now.Hp : was) - was;
    }

    /// <summary>
    /// A body consumed whole, in a burst of bloody mist: <paramref name="share"/> of what it had into core storage and of a biomass (the
    /// Sleeper tool's blast takes one a body), the rest mulched; what can't fit is left in a bag where it lay (<see cref="Carcass"/>).
    /// </summary>
    void Consume(object body, float share)
    {
        Vector3 lay = Carcass.At(Zone, body);
        _ground ??= new GroundWork(() => Zone);
        Carcass.Take(Zone, body, (id, n, spent) =>
        {
            int keep = Math.Min(n, _ground.Settle(id, n * share)), put = keep > 0 ? Put(id, keep, spent) : 0;
            return n - (keep - put);
        });
        _ground.Earn(Biomass, share, Give);
        Taken++;
        Zone.Blood.Pop(lay + Vector3.Up * 0.5f, (body is Town.Person p ? p.Looks : ((Creature)body).Species)?.Blood ?? Flesh, 40);
    }

    /// <summary>
    /// A harvester's sweep: every plant rooted under its blades or ahead of them, its width wide and out to its reach, and no higher
    /// than its blades' top, and every tree whose trunk, limbs or crown come within them (<see cref="Met"/>), is eaten where it
    /// stands from the blades' height down (rocks are ridden over), however low it grows; and
    /// every animal there is harmed, or its body consumed, however small (its rays, a metre apart, pass either side of one).
    /// </summary>
    void MowAround(Slice.Player.Sleeper by, Int3 at, Block b, SliceRules.WorkingPart part, float seconds)
    {
        float cell = S.Grid.CellSize;
        Vector3 Point(float x, float y, float z) => _v.ToWorld(S.PointOf(at, b, new N.Vector3(x, y, z)) * cell);
        Vector3 face = Point(0f, 0f, -0.5f), ahead = (face - Point(0f, 0f, 0f)).Normalized(), edge = Point(0.5f, 0f, -0.5f) - face, top = Point(0f, 0.5f, -0.5f) - face;
        float half = edge.Length(), high = top.Length();
        if (half < 1e-3f || high < 1e-3f) return;
        Vector3 across = edge / half, up = top / high;
        HashSet<long> met = Met(face, ahead, across, up, half, high, part.Reach);
        foreach (TerrainStreamer.PlantSighting p in Zone.Streamer.FloraNear(face + ahead * part.Reach * 0.5f, part.Reach * 0.5f + half + (met.Count > 0 ? SurfaceZone.TreeReach : 0.5f)).Concat(Zone.Shredding).ToList())
        {
            if (Zone.Gone(p.Id) || SurfaceZone.IsBoulder(p.Kind)) continue;
            Vector3 d = p.Root - face;
            float along = d.Dot(ahead);
            if (!met.Contains(p.Id) && (along < -0.5f || along > part.Reach || MathF.Abs(d.Dot(across)) > half + Brush || d.Dot(up) > high)) continue;
            Mow(p, part.Wear * part.Consume * seconds, MathF.Max(0.2f, -d.Dot(up)), part.Consume, ahead);
        }
        float living = part.Harm * part.Consume * seconds;
        foreach (LifePatch patch in Zone.Wildlife.Patches)
            foreach (Creature c in patch.Sim.Creatures.ToList())
            {
                if (c.Dead && c.Species.Id == CharacterModel.Sleeper.Id) continue;
                Vector3 mid = c.Dead ? Carcass.At(Zone, c) : patch.FromPatch(c.Position), d = mid - face;
                float along = d.Dot(ahead), r = c.Radius;
                if (along < -0.5f - r || along > part.Reach + r || MathF.Abs(d.Dot(across)) > half + r || d.Dot(up) > high || d.Dot(up) < -high - MaxRows * RowGap - r) continue;
                if (!_struck.Add(c)) continue;
                if (c.Dead) Consume(c, part.Consume);
                else Hurt(c, by, living, mid);
            }
    }

    readonly BoxShape3D _swept = new();

    /// <summary>How far past its drum's ends a harvester still takes what it brushes by, m.</summary>
    const float Brush = 0.3f;

    /// <summary>
    /// The trees with any of their solid self in a harvester's way: across its blades, out to its reach, from its hull's top down to
    /// what hangs under it. Found by their colliders, as the hull meets them: by their roots alone a thick trunk or a low crown stopped the hull
    /// before the blades had it in reach.
    /// </summary>
    HashSet<long> Met(Vector3 face, Vector3 ahead, Vector3 across, Vector3 up, float half, float high, float reach)
    {
        const float Behind = 0.5f;
        var (_, hi) = S.Bounds();
        float top = MathF.Max(high, (_v.ToWorld(N.Vector3.UnitY * (hi.Y + 0.5f) * S.Grid.CellSize) - face).Dot(up)), under = high + MaxRows * RowGap;
        _swept.Size = new Vector3((half + Brush) * 2f, top + under, reach + Behind);
        var at = new Transform3D(new Basis(across, up, -ahead), face + ahead * (reach - Behind) * 0.5f + up * (top - under) * 0.5f);
        var met = new HashSet<long>();
        foreach (Godot.Collections.Dictionary hit in Zone.Query.Overlaps(_swept, at, Mask.Trees, 64))
            if (Zone.TreeAt(((Rid)hit["rid"], (int)hit["shape"]), out FloraTree tree) && tree.Mass > 0f) met.Add(tree.Id);
        return met;
    }

    /// <summary>A living animal harmed by a part, in a spray of blood.</summary>
    void Hurt(Creature c, Slice.Player.Sleeper by, float harm, Vector3 at)
    {
        Zone.Wildlife.Damage(c, harm, by);
        Harmed += harm;
        Zone.Dust.Puff(at, Flesh, 0.5f);
    }

    /// <summary>Wears the ground where a digging part's ray meets it, the ore into core storage.</summary>
    void Dig(SliceRules.WorkingPart part, Vector3 from, Vector3 dir, float reach, float seconds)
    {
        Ground terrain = Zone.Planet.Terrain;
        if (!terrain.Ray(from.ToNumerics(), dir.ToNumerics(), reach, out GroundHit met) || terrain.Check(met.Cell, EditKind.Tool) != Verdict.Removable) return;
        _ground ??= new GroundWork(() => Zone);
        PlanetEdit edit = _ground.Wear(met.Cell, Zone.Data.Rules.Tool.GatherRate * part.Rate * seconds, part.Radius, from, part.Reach, Give);
        Vector3 at = new(met.Cell.X + 0.5f, met.Cell.Y + 0.5f, met.Cell.Z + 0.5f);
        if (edit.Removed.Count > 0)
        {
            Dug += edit.Removed.Count;
            Zone.Dust.Burst(edit.Removed, from);
            Zone.Sfx.Play(Sfx.Sound.Dig, at, 0.8f, -6f);
        }
        else Zone.Dust.Puff(at, Zone.Grit(at), 0.4f);
    }

    /// <summary>
    /// Wears a plant, in a spray of mulch. Eating (<paramref name="share"/> above 0) it eats it where it stands, from <paramref name="cut"/>
    /// m up it down (<see cref="SurfaceZone.Shred"/>), and takes that share of what it gives by the share eaten (a tree's wood, a plant's
    /// biomass); else it only wears it, a tree it fells falling away along <paramref name="dir"/>.
    /// </summary>
    void Mow(in TerrainStreamer.PlantSighting plant, float wear, float cut, float share, Vector3 dir)
    {
        if (!_struck.Add(plant.Id)) return; // (once a pulse, however many of its rays meet it)
        bool tree = TreeFx.IsTree(plant.Kind);
        GalHack.Plants.Plant species = Zone.SpeciesOf(plant.Plant);
        double eaten = share > 0f ? Zone.Shred(plant, wear, MathF.Max(0.2f, cut)) : Zone.WearPlant(plant, wear, dir);
        SliceRules.PlantRules rules = Zone.Data.Rules.Plants;
        float size = Math.Clamp(plant.Scale, 0.5f, 3f);
        _ground ??= new GroundWork(() => Zone);
        double whole = Math.Max(1.0, Math.Round(Zone.Data.Rules.Materials.BiomassPerPlant * size));
        _ground.Earn(tree ? Wood : Biomass, whole * (tree ? rules.TreeYield : 1f) * eaten * share, Give);
        Vector3 spray = plant.Root + Vector3.Up * MathF.Max(0.2f, cut);
        Zone.Trees.Leaves(spray, TreeFx.LeafOf(plant.Kind, species), tree ? 10 : 6, 0.6f);
        if (tree && species != null && share > 0f) Zone.Dust.Puff(spray, new Color(species.Bark.R, species.Bark.G, species.Bark.B), 0.6f); // wood chips
        if (Zone.Gone(plant.Id)) Felled++;
    }

    /// <summary>Whole items into core storage (what doesn't fit is lost to the ground), counted.</summary>
    void Give(string id, int n) => Put(id, n);

    int Put(string id, int n, double spent = 0)
    {
        int put = _v.Storage.Add(id, n, spent);
        if (put > 0) Gathered[id] = Gathered.GetValueOrDefault(id) + put;
        return put;
    }
}
