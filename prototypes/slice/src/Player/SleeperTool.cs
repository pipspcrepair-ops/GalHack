using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Terrain;
using Godot;
using GalHack.Arms;
using HitKind = GalHack.Arms.HitKind;
using SInt3 = GalHack.Structures.Int3;
using Planets.Gen;
using Planets.Look;
using PlanetSurface.Fx;
using PlanetSurface.Terrain;
using Slice.Game;
using Slice.Items;
using Slice.Places;
using Slice.Surface;
using TerrainDigging.Terrain;
using Wildlife;
using Layers = GalHack.Physics.Layers;
using ToolWork = Slice.Game.SliceRules.ToolWork;

namespace Slice.Player;

/// <summary>The Sleeper tool's two modes (Q switches): gather (blue) and repair (green).</summary>
public enum ToolMode { Gather, Repair }

/// <summary>
/// The Sleeper tool, an item on the toolbar (design: the Sleeper tool). Gather is one mode:
/// every pulse is a short blast of lightning from the barrel tip, with a crackle, a thunderclap, a
/// flash that lights the surroundings and a kick. What it meets decides what it does (the shot
/// pipeline's own hit test, <see cref="Slice.Arms.ArmsHost.Sweep"/>): a person gets a short arc that
/// chips a little damage and stuns them in their flinch; a creature takes the blast; a block on a
/// core a sleeper owns comes away whole into the bag at once; one on no core (a wreck's) is worked through
/// and comes apart into its components; a block on anyone else's core
/// takes damage, arcs crawling over it, and gives up a share of what it was made of as it goes; ore,
/// ground, plants and places are gathered as before (terrain-digging's rules: bedrock and anchored
/// ground refuse), with the lightning arcing to what is worked. Repair is a luminous green cone,
/// harmless to anyone and anything: it mends a damaged block, or restores a destroyed one, when the
/// bag or the core's storage holds what it takes. The two drills are the same tool working another way (<see cref="ToolWork"/>): the
/// mining drill does all of it by its head's touch (<see cref="Met"/>), the plasma drill by a steady stream of plasma, and neither
/// throws lightning. Every ray is the zone's look (<see cref="SurfaceZone.Look(Slice.Player.Survivor, float, Mask, out LookHit)"/>)
/// on the beam's mask, so inside a vessel the tool meets the vessel's own walls, and the nearest thing along it is what it works.
/// </summary>
public sealed class SleeperTool
{
    /// <summary>The world it acts on: the one its sleeper is in, read on every use, so it goes with them across a jump (tests' world probe reads it).</summary>
    public SurfaceZone Zone => _user.Body.Zone;
    /// <summary>The sleeper using it: its blasts and blows are theirs (T2.5 gives every sleeper their own tools).</summary>
    readonly Sleeper _user;
    Survivor _survivor => _user.Body;
    Suit _suit => _user.Suit;
    PlayerInventory _pack => _user.Pack;
    readonly SliceRules.ToolRules _rules;
    readonly SliceRules.MaterialRules _yields;
    readonly Rng _pitch = new(19); // its sounds' spread (an effect)

    public ToolMode Mode = ToolMode.Gather;

    // What it works with: its world's own systems, read through its world each time.
    /// <summary>The world's standing places: the tool salvages their blocks and dressing and breaks their hidden walls.</summary>
    public PoiPlaces Places => Zone.Places;
    Debris Debris => Zone.Dust;
    Sfx Sfx => Zone.Sfx;
    ShotFx Fx => Zone.Arms.Flashes;
    /// <summary>The world's shot pipeline: its hit test, its sound pool and the hit confirmation.</summary>
    public Slice.Arms.ArmsHost Arms => Zone.Arms;
    /// <summary>The build tool: blocks that come away go through its take-down, destroyed ones come back through its restore (passed in when it is made).</summary>
    public readonly Slice.Construction.BuildTool Builder;

    /// <summary>Every pulse the tool lands, on the tick it is drawn: a sharper jolt on top of the tool's shake (a gathering pulse's lighter, by this share of a blast's).</summary>
    public event Action<float> Shook;

    /// <summary>Fire held in gather on the last tick: the tool shakes in the hand all the while.</summary>
    public bool Firing { get; private set; }

    /// <summary>The held tool's barrel tip in the world, when the hands show it (set by <see cref="Hands"/>); null otherwise.</summary>
    public Func<Vector3?> HeldMuzzle;

    /// <summary>What the tool did, for the visor ("+12 Iron ore", "BEDROCK").</summary>
    public event Action<string, Color> Said;

    /// <summary>Ore cells dug (for experience), plants cut, a creature hit.</summary>
    public event Action<int> OreDug;
    public event Action PlantCut;
    public event Action<Creature> CreatureHit;
    /// <summary>A shot landed on a den's worm mass.</summary>
    public event Action<WormMass> MassHit;

    /// <summary>The same hit, with where it landed and which way it was going.</summary>
    public event Action<Creature, Vector3, Vector3> CreatureStruck;

    /// <summary>How far a blast carries, m: what lives round here turns to look.</summary>
    const float ShotHeard = 45f;

    /// <summary>Items gathered since the start, by id (tests and stats).</summary>
    public readonly SortedDictionary<string, int> Gathered = new(StringComparer.Ordinal);

    /// <summary>What was set down because the pack was full.</summary>
    public event Action<Bill> Overflowed;

    public int PlantsCut { get; private set; }
    public int OreCells { get; private set; }

    /// <summary>Ore broken off tell rocks so far (a few a pulse), apart from what the cells gave.</summary>
    public int TellOre { get; private set; }
    /// <summary>Pulses landed: bolts of lightning, or a drill's (each one shakes the tool).</summary>
    public int Shots { get; private set; }
    /// <summary>People zapped and stunned, blocks taken whole, foreign blocks blasted, blocks repaired and restored (tests).</summary>
    public int Zapped { get; private set; }
    public int Stunned { get; private set; }
    public int TakenWhole { get; private set; }
    public int Extracted { get; private set; }
    public int Repaired { get; private set; }
    public int Restored { get; private set; }
    /// <summary>What the last repair pulse did (tests and the visor's line).</summary>
    public string LastMend { get; private set; } = "";

    public bool HasTarget { get; private set; }
    public Int3 Target { get; private set; }
    public Verdict TargetVerdict { get; private set; }
    public string TargetLabel { get; private set; } = "";

    /// <summary>The crosshair is on a structure's block nearer than any ground (the tool can't dig it).</summary>
    public bool OnBlock { get; private set; }

    /// <summary>The crosshair is on a structure's block or deco piece the build tool's take-down has outlined (its verdict is the label).</summary>
    public bool OnStructure { get; private set; }

    /// <summary>The crosshair is on a place's block, a piece of its dressing or a registered wreck, nearer than the ground: the tool works that.</summary>
    public bool OnPlace => _placeHit != null || _wreck != null;

    /// <summary>The crosshair is on an ore tell rock (an outcrop or scree over a deposit) that still has ore to give.</summary>
    public bool OnTell => _tell != null;
    /// <summary>The deposit whose ore rock the tool is on, if any.</summary>
    public Deposit? Tell => _tell;
    /// <summary>The pulses a deposit's ore rock still has in it.</summary>
    public int TellLeft(Deposit d) => TellPulses - _tellsWorked.GetValueOrDefault((d.X, d.Y));
    Deposit? _tell;
    readonly Dictionary<(double, double), int> _tellsWorked = new();
    /// <summary>Pulses a tell rock takes to break down; each gives a little of its ore.</summary>
    public const int TellPulses = 4, TellOrePerPulse = 1;
    public PoiPlaces.Hit? PlaceHit => _placeHit;
    PoiPlaces.Hit? _placeHit;
    SalvageSite _wreck;
    Vector3 _placePoint;

    /// <summary>A block or piece came away (experience by the piece).</summary>
    public event Action Salvaged;

    float _cooldown;
    double _thunderAt = -10;

    public SleeperTool(Sleeper user, Slice.Construction.BuildTool builder)
    {
        static T Given<T>(T it, string name) where T : class => it ?? throw new ArgumentNullException(name, $"a sleeper tool is made with its {name}");
        _user = Given(user, nameof(user));
        Builder = Given(builder, nameof(builder));
        SliceRules rules = user.Body.Zone.Data.Rules; // (the game's rules: the same in every world)
        _rules = rules.Tool;
        _yields = rules.Materials;
        _ground = new GroundWork(() => Zone);
        _mending = new Mending(() => Zone);
    }

    SliceRules.LightningRules Bolt => _rules.Lightning;

    /// <summary>One tick with the trigger held or not.</summary>
    public void Tick(float dt, bool trigger)
    {
        _cooldown -= dt;
        Aim();
        // On a block of ours or a wreck's: outlined, with what it gives. Someone else's isn't ours to take down.
        OnStructure = Mode == ToolMode.Gather && Builder.AimTakeDown(Tier.Reach == null ? null : Reach);
        if (OnStructure && Builder.TargetDevice == null && Builder.TargetVessel.Structure.Claim is { Ours: false } c && c != Claim.None) { OnStructure = false; Builder.Hide(); }
        if (OnStructure) TargetLabel = Builder.Verdict;
        BlockHealth = HealthOn(Mode == ToolMode.Repair ? _rules.Repair.Range : Tier.Reach == null ? Bolt.Range : Reach);
        Firing = trigger && !_suit.Dead && Mode == ToolMode.Gather;
        Run(dt);
        if (!trigger || _suit.Dead) return;
        if (Mode == ToolMode.Repair) Mend(dt);
        else if (_cooldown <= 0f) Blast();
    }

    // ---- The drills --------------------------------------------------------------------------------

    /// <summary>
    /// What a drill's work is on, met along the look on this tick: the point and which way its surface faces, what structure it is part of,
    /// whether it is the ground itself, a body, or a plant or rock that stands (that one). The digging, the drawn head or stream, the grit and the sound all go by this one point.
    /// </summary>
    public readonly record struct Meeting(Vector3 At, Vector3 Normal, float Distance, Slice.Vessels.Vessel On, bool Ground, bool Flesh = false, TerrainStreamer.PlantSighting? Plant = null, SInt3 Cell = default)
    {
        /// <summary>The point as it is drawn on a rendered frame: on a structure that moves, where it is drawn then.</summary>
        public Func<Vector3> Drawn()
        {
            Vector3 at = At;
            if (On is not { } v) return () => at;
            Vector3 local = v.Body.FromWorld(at.ToNumerics()).ToGodot();
            return () => GodotObject.IsInstanceValid(v.Drawn) ? v.DrawTransform * local : at;
        }
    }

    /// <summary>What the mining drill's head touches or the plasma drill's stream lands on, or null (always, for the Sleeper tool).</summary>
    public Meeting? Met { get; private set; }

    /// <summary>
    /// How far along the look the tool in hand works, m from the eye, and how far off a cell a pulse of it may wear. The mining drill's is
    /// how far the look goes before it is out of the arms' reach of the hips (<see cref="Touches"/>): a wall, the ground, a roof, all by that one length.
    /// </summary>
    public float Reach
    {
        get
        {
            if (Tier.Work != ToolWork.Touch) return Tier.Reach ?? _rules.Reach;
            Vector3 up = _survivor.WorldEye() - _survivor.WorldHips();
            float along = up.Dot(_survivor.WorldLook());
            return MathF.Sqrt(MathF.Max(0f, along * along - up.LengthSquared() + Tier.Reach.Value * Tier.Reach.Value)) - along;
        }
    }
    float Depth => Tier.Depth ?? Reach;

    /// <summary>
    /// The mining drill's one rule of touch: what a sleeper's hips, trunk, arm and drill come to, m from the hips, which way it lies. A body, living
    /// or dead, too, but measured as if none of it were lower than the sleeper's own feet: so in the open it is hit no further off than the rock is, and
    /// down a hole at their feet as deep as the drill digs one, so that nothing sits safe in a pit it made.
    /// </summary>
    bool Touches(Vector3 at, bool body)
    {
        Vector3 up = _survivor.WorldUp();
        if (body) at += up * MathF.Max(0f, (_survivor.WorldFeet - at).Dot(up));
        return at.DistanceTo(_survivor.WorldHips()) <= Tier.Reach + 1e-3f;
    }

    /// <summary>What a pulse meets first along the look (the shots' own hit test, within what the tool in hand reaches).</summary>
    bool Meets(Vector3 eye, Vector3 dir, out ShotHit hit) =>
        Arms.Sweep(eye.ToNumerics(), (eye + dir * (Tier.Work == ToolWork.Lightning ? Bolt.Range : Depth)).ToNumerics(), _user, _user.Id, 0f, Slice.Vessels.ShieldsPassed.Ours, out hit) // (a tool works on ours through its own shield)
        && (Tier.Work != ToolWork.Touch || Touches(hit.Point.ToGodot(), hit.Kind is HitKind.Person or HitKind.Creature or HitKind.Player));

    /// <summary>The dead body a pulse takes, no further along the look than this; and how far off it is met.</summary>
    object Body(Vector3 eye, Vector3 dir, float within, out float at) =>
        Carcass.Along(Zone, eye, dir, within, out at) is { } body && (Tier.Work != ToolWork.Touch || Touches(eye + dir * at, true)) ? body : null;

    /// <summary>The nearest thing a drill's head or stream meets: what stops a shot, and what doesn't (a loose thing, a place's furniture, a plant's stem, a body).</summary>
    Meeting? Meet(Vector3 eye, Vector3 dir)
    {
        Meeting? met = null;
        float far = Depth;
        if (Meets(eye, dir, out ShotHit hit))
        {
            far = hit.Distance;
            // (A stone or a slab of the world's dressing is the ground it lies on, as every other tool has it: they dig under it. A deposit's marker is broken first, Aim's to say.)
            bool ground = hit.Kind == HitKind.Ground && Zone.HasGround && (hit.Thing == null || Zone.Streamer.IsGround(hit.Thing as GodotObject) || hit.Thing is Node stone && Zone.Infra.IsAncestorOf(stone));
            // (A tree or a rock it met by its solid: that plant, wherever on it the look is. Its stem alone is thinner than a boulder is.)
            TerrainStreamer.PlantSighting? plant = hit.Thing is Rid solid && Arms.PlantMet(solid, hit.CellX, hit.Point.ToGodot(), out TerrainStreamer.PlantSighting found) ? found : null;
            met = new(hit.Point.ToGodot(), hit.Normal.ToGodot(), far, hit.Thing as Slice.Vessels.Vessel, ground, hit.Kind is HitKind.Person or HitKind.Creature or HitKind.Player, plant, new SInt3(hit.CellX, hit.CellY, hit.CellZ));
        }
        if (Zone.Look(_survivor, MathF.Min(far, Reach), Mask.Work, out LookHit w) && w.Distance < far - 0.01f)
            met = new(w.Point, w.Normal, far = w.Distance, w.Vessel, false, Cell: w.Cell);
        // (One with nothing solid to it, by its stem. A rock, a crystal or a tree is met where it stands, above, and not beside it.)
        if (Zone.Look(_survivor, MathF.Min(far, Reach), Mask.Plants, out LookHit stem) && stem.Thing is TerrainStreamer.PlantSighting s && !Zone.Streamer.SolidsNear(s.Root, 4f).Any(o => o.solid.Id == s.Id)) met = new(stem.Point, stem.Normal, far = stem.Distance, null, false, Plant: s);
        if (Body(eye, dir, far, out float at) != null) met = new(eye + dir * at, -dir, at, null, false, Flesh: true);
        return met;
    }

    /// <summary>How long a drill works at nothing before it says why nothing is dug, s: a moment, as it goes on to the next of the ground.</summary>
    const float ApartSeconds = 0.4f;
    float _apart;

    /// <summary>A drill's running, each tick its trigger is held: the plasma's stream, its sound, and the word, once a hold, that nothing is dug: the mining drill touches nothing, or the plasma lands on ground that isn't whole within its reach.</summary>
    void Run(float dt)
    {
        if (!Firing || Tier.Work == ToolWork.Lightning) { _apart = 0f; return; }
        bool plasma = Tier.Work == ToolWork.Plasma, idle = plasma ? Met is { Ground: true } && !HasTarget : Met == null;
        if (plasma)
        {
            Fx.Plasma(this, Muzzle, Met?.Drawn() ?? (() => _survivor.WorldEye() + _survivor.WorldLook() * Reach), Met?.Normal, Met?.On?.Drawn);
            Arms.Sounds.Run(this, ToolLoop.Plasma, Muzzle());
        }
        else Arms.Sounds.Run(this, Met == null ? ToolLoop.Drill : ToolLoop.Bite, Met?.At ?? Muzzle());
        if (_apart >= ApartSeconds) return; // (said: not again till the trigger is let go)
        _apart = idle ? _apart + dt : 0f;
        if (_apart >= ApartSeconds) Said?.Invoke("OUT OF RANGE", Tones.Warning);
    }

    /// <summary>The hit points and the most of the block the tool is on within its range (a structure's, a wreck's or a place's), or of the plant it would cut, or null: the visor shows them over the reticle.</summary>
    public (float Hp, float Max)? BlockHealth { get; private set; }

    (float, float)? HealthOn(float range)
    {
        if (!Zone.Look(_survivor, range, Mask.Work, out LookHit look)) return PlantOn();
        if (look.Vessel is Slice.Vessels.Vessel v)
        {
            if (!v.Structure.TryGetBlock(look.Cell, out SInt3 anchor, out GalHack.Structures.Block b)) return null;
            float max = v.Structure.StatsOf(b).MaxHp;
            if (Mode != ToolMode.Gather || v.Structure.Claim != Claim.None) return (b.Hp, max);
            // A wreck's: what is left to work through, of the piece on it or of the block.
            if (Builder.TargetVessel == v && Builder.AimedDeco() is { } deco) return (DecoHp(deco.Piece) - deco.Worn, DecoHp(deco.Piece));
            return (MathF.Max(0f, b.Hp - v.Hits.Worked.GetValueOrDefault(anchor)), max);
        }
        if (Places.Resolve(look.Collider, look.Point, look.Normal, out PoiPlaces.Hit h, look.Shape)) return Places.Health(h);
        return PlantOn();
    }

    /// <summary>The plant the gather blast would wear (<see cref="CutPlant"/>'s), as its hit points.</summary>
    (float, float)? PlantOn() =>
        Mode == ToolMode.Gather && PlantAimed(out TerrainStreamer.PlantSighting s) && !Zone.Planet.Felled.Contains(s.Id) ? Zone.PlantHealth(s) : null;

    /// <summary>The plant the look meets within the cut's reach (a plant reaches half a metre past it); a drill's, the one its work is on.</summary>
    bool PlantAimed(out TerrainStreamer.PlantSighting plant)
    {
        TerrainStreamer.PlantSighting? on = Tier.Work != ToolWork.Lightning ? Met?.Plant
            : Zone.Look(_survivor, _rules.CutReach + 0.5f, Mask.Plants, out LookHit look) && look.Thing is TerrainStreamer.PlantSighting s ? s : null;
        plant = on ?? default;
        return on != null;
    }

    // ---- Aim -----------------------------------------------------------------------------------

    /// <summary>Where the beam was aimed from (the eye), world: it digs only within its reach of there.</summary>
    Vector3 _eye;

    void Aim()
    {
        Vector3 eye = _eye = _survivor.WorldEye(), dir = _survivor.WorldLook();
        GalHack.Terrain.Ground terrain = Zone.HasGround ? Zone.Planet.Terrain : null; // (space has no ground to dig)
        GroundHit met = default;
        Met = Tier.Work == ToolWork.Lightning ? null : Meet(eye, dir);
        Int3 cell;
        float ground;
        if (Tier.Work == ToolWork.Touch)
        {
            // Whatever ground the head is on it wears: the drawn surface and the cells under it lie up to a metre apart, so the look's own line through the cells may miss it.
            cell = default;
            HasTarget = Met is { Ground: true } on && Touched(terrain, on.At + dir * 0.25f, eye, out cell);
            ground = Met?.Distance ?? 0f;
        }
        else
        {
            HasTarget = terrain != null && terrain.Ray(eye.ToNumerics(), dir.ToNumerics(), Reach, out met) && GroundWork.Within(met.Cell, eye, Reach); // (a cell it reaches the whole of: it digs nothing past its reach)
            cell = met.Cell;
            ground = met.Distance;
        }
        // The nearest thing the beam meets: a structure's block (the one you are in, from inside) or a device nearer than the
        // ground blocks the dig; a place's block or piece, a wreck or an ore rock is worked instead.
        bool seen = Zone.Look(_survivor, Reach, Mask.Work, out LookHit p);
        OnBlock = seen && (p.OnBlock || Zone.Devices.Exists(d => d.Collider == p.Collider)) && (!HasTarget || p.Distance < ground);
        TargetLabel = "";
        _placeHit = null;
        _wreck = null;
        _tell = null;
        if (seen && !OnBlock && (!HasTarget || p.Distance < ground + 0.05f))
        {
            _placePoint = p.Point;
            if (Places.Resolve(p.Collider, p.Point, p.Normal, out PoiPlaces.Hit h, p.Shape)) _placeHit = h;
            else _wreck = Places.SalvageOf(p.Collider);
            if (!OnPlace && Zone.HasGround && p.Collider is Node solid && Zone.Infra.IsAncestorOf(solid)) _tell = TellAt(p.Point); // the rock itself: a trunk or the ground over a deposit is no tell
            if (OnPlace)
            {
                TargetLabel = _placeHit is PoiPlaces.Hit ph ? Places.Label(ph) : _wreck.Name.ToUpperInvariant();
                return;
            }
        }
        if (OnBlock)
        {
            return; // a structure's block: nothing by the crosshair (where you are is on the CORE tab)
        }
        if (!HasTarget) return;
        Target = cell;
        TargetVerdict = terrain.Check(cell, EditKind.Tool);
        CellMaterial m = terrain.Material(cell);
        // Only ore is named by the crosshair: something you can take (plain ground says nothing).
        TargetLabel = m == CellMaterial.Ore && TargetVerdict != Verdict.Bedrock ? (OreOf(Zone.Planet.Source.OreKindAt(cell))?.Name ?? "Ore").ToUpperInvariant() : "";
    }

    /// <summary>The solid cell whose middle is nearest a point of the ground's surface, of those a pulse may wear.</summary>
    bool Touched(GalHack.Terrain.Ground terrain, Vector3 at, Vector3 eye, out Int3 cell)
    {
        cell = default;
        float best = float.MaxValue;
        Int3 on = Int3.Floor(at.ToNumerics());
        for (int y = -1; y <= 1; y++)
        for (int z = -1; z <= 1; z++)
        for (int x = -1; x <= 1; x++)
        {
            Int3 c = new(on.X + x, on.Y + y, on.Z + z);
            float d = new Vector3(c.X + 0.5f, c.Y + 0.5f, c.Z + 0.5f).DistanceTo(at);
            if (d >= best || terrain.Material(c) == CellMaterial.Air || !GroundWork.Within(c, eye, Depth)) continue;
            (cell, best) = (c, d);
        }
        return best < float.MaxValue;
    }

    // ---- Gather --------------------------------------------------------------------------------

    /// <summary>The raw item a deposit kind gives (shared/Items' deposit field).</summary>
    public ItemDef OreOf(DepositKind kind) => _ground.OreOf(kind);

    /// <summary>The hand tool in hand (the item id), which sets how fast and how wide it gathers; Game sets it each tick.</summary>
    public string ItemId = "sleeper-tool";
    SliceRules.ToolTier Tier => _rules.TierOf(ItemId);

    /// <summary>Damage one pulse does at the centre: the gather rate of the tool, over one interval.</summary>
    float Power => _rules.GatherRate * Tier.Rate * _rules.DigInterval;

    /// <summary>The ground it has worn and what it has earned in fractions (shared with every tool that wears the ground).</summary>
    readonly GroundWork _ground;
    /// <summary>What has been earned and is not yet a whole item, all told (tests).</summary>
    public double Owed => _ground.Owed();

    /// <summary>Hurt cells still being remembered (tests and stats).</summary>
    public int ChippedCells => _ground.Chipped;

    /// <summary>Earns a share of something: whole items go to the pack as the fractions add up.</summary>
    void Earn(string id, double amount, SortedDictionary<string, int> got) => _ground.Earn(id, amount, Give, got);

    /// <summary>
    /// One pulse of the beam at the target: it wears the cell under the crosshair, and less the
    /// cells about it, and resources trickle in as it does. A cell that has taken all it can is gone
    /// (the terrain store holds a cell whole, so the ground sinks a cell at a time, never in partial
    /// density). Bedrock and anchored ground refuse.
    /// </summary>
    public PlanetEdit Dig()
    {
        if (!HasTarget) return null;
        _cooldown = _rules.DigInterval;
        GalHack.Terrain.Ground terrain = Zone.Planet.Terrain;
        Vector3 at = Met?.At ?? new(Target.X + 0.5f, Target.Y + 0.5f, Target.Z + 0.5f);
        Verdict verdict = terrain.Check(Target, EditKind.Tool);
        if (verdict != Verdict.Removable)
        {
            _cooldown = 0.35f;
            var refused = new PlanetEdit(EditKind.Tool);
            if (verdict == Verdict.Bedrock) { refused.Bedrock = 1; Said?.Invoke("BEDROCK", Tones.Warning); }
            else if (verdict == Verdict.Anchored) refused.Anchored = 1;
            else refused.AlreadyAir = 1;
            Sfx.Play(Sfx.Sound.Clank, at);
            return refused;
        }
        _suit.Worked();
        var got = new SortedDictionary<string, int>(StringComparer.Ordinal);
        PlanetEdit edit = _ground.Wear(Target, Power, Tier.Radius, _eye, Depth, Give, got);
        int ore = 0;
        foreach (RemovedCell r in edit.Removed) if (r.Material == CellMaterial.Ore) ore++;
        if (edit.Removed.Count > 0)
        {
            OreCells += ore;
            if (ore > 0) OreDug?.Invoke(ore);
            Debris.Burst(edit.Removed, _survivor.WorldEye());
            Sfx.Play(Sfx.Sound.Dig, at);
            if (ore > 0) Sfx.Play(Sfx.Sound.Ore, at, 1f, -4f);
        }
        else
        {
            // Still chipping: a puff of grit and a low scrape.
            Debris.Puff(at, Zone.Grit(at), 0.35f);
            Sfx.Play(Sfx.Sound.Dig, at, 0.8f, -9f);
        }
        return edit;
    }

    /// <summary>The deposit whose tell rock stands at a point (its outcrop or scree, within the ore body's radius), if it still has rock to break.</summary>
    Deposit? TellAt(Vector3 point)
    {
        var world = Zone.Planet;
        double px = Mathx.WrapX(point.X, world.Width), pz = Mathx.Wrap(point.Z, world.Height);
        foreach (Deposit d in world.Map.Deposits.InRect(px - 8, pz - 8, px + 8, pz + 8))
        {
            if (PlanetSurface.Infra.InfraLayer.TellOf(d) == GalHack.Deco.DecoTellKind.Fracture || !PlanetSurface.Infra.InfraLayer.HasTell(world, d)) continue;
            double dx = Mathx.Wrap(px - d.X, world.Width), dz = Mathx.Wrap(pz - d.Y, world.Height);
            float r = PlanetTerrainSource.OreRadius(d) + 0.6f;
            if (dx * dx + dz * dz > r * r) continue;
            return _tellsWorked.GetValueOrDefault((d.X, d.Y)) < TellPulses && !world.Felled.Contains(PlanetSurface.Infra.InfraLayer.TellId(d)) ? d : (Deposit?)null;
        }
        return null;
    }

    /// <summary>One pulse on an ore tell rock: it gives a little of its ore, and after a few pulses it is broken down and the tool digs on through to the ground.</summary>
    void WorkTell()
    {
        Deposit d = _tell.Value;
        _cooldown = _rules.DigInterval;
        _suit.Worked();
        // A faster tool takes the rock down in fewer pulses, a share of the ore in each.
        int worked = _tellsWorked.GetValueOrDefault((d.X, d.Y)), pulses = Math.Min(TellPulses - worked, (int)MathF.Ceiling(Tier.Rate));
        _tellsWorked[(d.X, d.Y)] = worked + pulses;
        Vector3 at = _placePoint;
        Sfx.Play(Sfx.Sound.Clank, at, 1.1f, -8f);
        Debris.Puff(at, Zone.Grit(at), 0.5f);
        if (OreOf(d.Kind) is ItemDef item)
        {
            Give(item.Id, TellOrePerPulse * pulses);
            TellOre += TellOrePerPulse * pulses;
        }
        // Worked through: the rock and its collider go, and the tool digs on into the ground under it.
        if (_tellsWorked[(d.X, d.Y)] >= TellPulses) Zone.Infra.BreakTell(d);
    }

    /// <summary>One pulse on a place's block or piece, or a wreck: it comes away once worked through, its materials into the pack.</summary>
    void WorkPlace()
    {
        _cooldown = _rules.DigInterval;
        _suit.Worked();
        float damage = Bolt.BlockPerSecond * _rules.DigInterval * Tier.Shot;
        var (got, message) = _wreck != null ? Places.Work(_wreck, damage) : Places.Work(_placeHit.Value, damage);
        Sfx.Play(Sfx.Sound.Clank, _placePoint, 1.25f, -12f);
        Debris.Puff(_placePoint, new Color(0.55f, 0.52f, 0.48f, 0.6f), 0.5f);
        if (got != null && !got.IsEmpty)
        {
            foreach (var (id, n) in got) Give(id, n);
            Salvaged?.Invoke();
        }
        if (!string.IsNullOrEmpty(message)) Said?.Invoke(message, got != null || message.Contains("room") ? Tones.Good : Tones.Caution);
    }

    void Give(string id, int n)
    {
        Gathered[id] = Gathered.GetValueOrDefault(id) + n;
        Bill left = _pack.Add(id, n);
        if (!left.IsEmpty) Overflowed?.Invoke(left);
    }

    /// <summary>What felled trees leave (the zone's).</summary>
    public TreeFx Trees => Zone.Trees;

    /// <summary>Trees that have fallen to the tool (tests).</summary>
    public int TreesFelled { get; private set; }

    /// <summary>
    /// Wears the plant nearest the crosshair within reach by the blast's wear, as a block is worn (<see cref="SurfaceZone.WearPlant"/>,
    /// the hit points weapons wear too): what it gives (biomass, a boulder's stone) comes by the share of its hit points
    /// taken, and once they are gone it is felled for good (<see cref="SurfaceZone.Fell(in TerrainStreamer.PlantSighting, Vector3)"/>),
    /// its collider gone in the same frame and the cut kept through streaming and saves. A tree falls over, leaving a stump.
    /// </summary>
    public bool CutPlant(out Vector3 struck)
    {
        struck = default;
        if (!PlantAimed(out TerrainStreamer.PlantSighting sighting) || Zone.Planet.Felled.Contains(sighting.Id))
            return false;
        Vector3 plant = sighting.Root;
        float scale = sighting.Scale, size = Math.Clamp(scale, 0.5f, 3f);
        Flora kind = sighting.Kind;
        GalHack.Plants.Plant species = Zone.SpeciesOf(sighting.Plant);
        bool tree = TreeFx.IsTree(kind), boulder = SurfaceZone.IsBoulder(kind);
        _suit.Worked();
        double share = Zone.WearPlant(sighting, BlastWear, plant - _survivor.WorldEye());
        SliceRules.PlantRules rules = Zone.Data.Rules.Plants;
        var got = new SortedDictionary<string, int>(StringComparer.Ordinal);
        if (boulder) Earn("stone", rules.BoulderStone * size * share, got);
        else
        {
            double scaleUp = tree ? rules.TreeYield : 1f;
            Earn(Biomass, Math.Max(1.0, Math.Round(_yields.BiomassPerPlant * size)) * scaleUp * share, got);
        }
        Vector3 crown = plant + Vector3.Up * (tree ? Math.Min(6f, species == null ? 2.2f * size + 1f : species.Height * scale * 0.5f) : 0.6f * size);
        struck = boulder ? plant + Vector3.Up * 0.4f : plant.Lerp(crown, 0.5f);
        if (boulder) Debris.Puff(Met?.At ?? plant + Vector3.Up * 0.4f, Zone.Grit(plant), 0.7f); // (a drill's: where it is on the rock)
        else Trees.Leaves(crown, TreeFx.LeafOf(kind, species), tree ? 14 : 8, tree ? 1.2f : 0.4f);
        Sfx.Play(Sfx.Sound.Dig, plant, tree ? 0.8f : 1.4f, -9f);
        if (Zone.Planet.Felled.Contains(sighting.Id))
        {
            PlantsCut++;
            PlantCut?.Invoke();
            if (tree)
            {
                TreesFelled++;
                Sfx.Play(Sfx.Sound.Dig, plant, 0.6f, -2f);
            }
        }
        return true;
    }

    /// <summary>The plating gun's beam from the barrel tip to the block it plates (call each frame it works).</summary>
    public void ShowBeam(Vector3 to) => Fx.Beam(Muzzle, to);

    // ---- Gather: the blast -----------------------------------------------------------------------

    /// <summary>Where the blast leaves the tool: the held tool's barrel tip, else low and to the right of the eye, out along the look.</summary>
    public Vector3 Muzzle() => HeldMuzzle?.Invoke() ?? MuzzleOf(_survivor);

    /// <summary>Where a blast or a shot leaves a sleeper's hands with nothing drawn there: low and to the right of the eye, out along the look.</summary>
    public static Vector3 MuzzleOf(Survivor body)
    {
        Vector3 eye = body.WorldEye(), dir = body.WorldLook();
        Vector3 right = dir.Cross(body.WorldUp());
        right = right.LengthSquared() < 1e-6f ? Vector3.Right : right.Normalized();
        Vector3 viewUp = right.Cross(dir).Normalized();
        return eye + dir * 0.55f + right * 0.17f - viewUp * 0.15f;
    }

    /// <summary>The Husk holding the survivor's head, if one is (set by the game): every blast goes into it.</summary>
    public Func<Creature> Seizer;
    /// <summary>A blast went into the Husk holding you: that breaks its hold.</summary>
    public event Action<Creature> SeizerHit;

    /// <summary>
    /// One blast of lightning at whatever the shot pipeline's hit test meets first along the look, within
    /// the blast's range: each kind of thing has its rule (see the class). It always flashes, crackles,
    /// thunders and kicks.
    /// </summary>
    void Blast()
    {
        _cooldown = _rules.ShotInterval;
        Vector3 eye = _survivor.WorldEye(), dir = _survivor.WorldLook();
        float damage = _rules.ShotDamage * Tier.Shot;
        if (Seizer?.Invoke() is { Dead: false } husk)
        {
            // A Husk's face against yours can't be missed: straight into it, at the head. Enough and it lets go.
            Vector3 face = Zone.Wildlife.WorldOf(husk) + Vector3.Up * husk.Species.Figure.Height * 0.88f;
            Hurt(husk, damage * 1.5f);
            SeizerHit?.Invoke(husk);
            CreatureHit?.Invoke(husk);
            CreatureStruck?.Invoke(husk, face, (face - eye).Normalized());
            Strike(face, Vector3.One * 0.2f, 3, attack: true);
            return;
        }
        if (Tier.Work == ToolWork.Touch && Met == null)
        {
            _cooldown = 0f; // the head turns in the air: nothing is worked, and the first touch bites at once
            return;
        }
        bool met = Meets(eye, dir, out ShotHit hit);
        float far = met ? hit.Distance : Tier.Work == ToolWork.Lightning ? Bolt.Range : Depth;
        Vector3 at = eye + dir * far;
        if (Harvest(eye, dir, far)) return;
        switch (met ? hit.Kind : HitKind.Ground)
        {
            case HitKind.Person:
                Zap((Town.Person)hit.Thing, at, dir);
                return;
            case HitKind.Creature when ((Creature)hit.Thing).Species is { Figure: not null, Husk: false }:
                Zap((Creature)hit.Thing, at, dir); // one of the wild's people: a raider, a wanderer
                return;
            case HitKind.Creature:
                var c = (Creature)hit.Thing;
                Hurt(c, damage * Zone.Wildlife.HitScale(c, at));
                CreatureHit?.Invoke(c);
                CreatureStruck?.Invoke(c, at, dir);
                Fx.Impact(at, -dir, ImpactKind.Creature, lit: false);
                Strike(at, Vector3.One * 0.3f, 3, attack: true);
                return;
            case HitKind.Field:
                var f = (Slice.Vessels.FieldHit)hit.Thing;
                // Aimed at one of our field's own emitters, past the edge of its sheet: the emitter, so the field, comes down whole.
                if (OnStructure && Builder.TargetVessel == f.Vessel && Enumerable.Range(0, 4).Any(i => f.Field.Corner(i) == f.Vessel.Structure.AnchorOf(Builder.TargetCell)))
                {
                    Blocks(f.Vessel, Builder.TargetCell, at, hit.Normal.ToGodot());
                    return;
                }
                Slice.Vessels.ForceFields.Hit(f.Vessel, f.Field, damage);
                Strike(at, new Vector3(0.6f, 0.6f, 0.05f), 3, attack: true);
                return;
            case HitKind.Shield:
                var sv = (Slice.Vessels.Vessel)hit.Thing;
                if (sv.Power.BubbleAt(new SInt3(hit.CellX, hit.CellY, hit.CellZ)) is { } shell) sv.Hits.Absorb(shell, BlastWear, hit.Point);
                Strike(at, Vector3.One * 0.4f, 3, attack: true);
                return;
            case HitKind.Ground when hit.Thing is WormMass mass:
                Arms.HurtMass(mass, damage);
                MassHit?.Invoke(mass);
                Strike(at, Vector3.One * 0.4f, 3, attack: true);
                return;
        }
        // A survival kit device of ours: packed up, back in the bag with its fuel.
        if (OnStructure && Builder.TargetDevice is { } kit)
        {
            Strike(kit.GlobalPosition + Vector3.Up * 0.5f, Vector3.One * 0.5f, 3);
            Builder.TakeDown(kit);
            TakenWhole++;
            return;
        }
        // Our own or a wreck's block or deco piece, outlined (from inside, the cabin's walls are met as ground).
        if (OnStructure)
        {
            Blocks(Builder.TargetVessel, Builder.TargetCell, at, -dir);
            return;
        }
        if (met && hit.Kind == HitKind.Block)
        {
            Blocks((Slice.Vessels.Vessel)hit.Thing, new SInt3(hit.CellX, hit.CellY, hit.CellZ), at, hit.Normal.ToGodot());
            return;
        }
        // Ground, a plant, a place or nothing: gathered as before (each pulse at the gathering rate), the bolt to what is worked.
        if (!OnBlock && OnPlace && _placeHit is { } dressed && (dressed.Piece != null || dressed.Door != null))
        {
            // A door or a piece of dressing: worn at the blast's rate, giving up its bill's share as it goes.
            var got = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var worked = Places.Work(dressed, BlastWear, out bool turned);
            foreach (var (id, n) in worked)
                if (Zone.Data.Items.Has(id)) Earn(id, n * Bolt.ExtractShare, got);
            if (turned) Said?.Invoke(PoiPlaces.Provoked, Tones.Caution);
            Sfx.Play(Sfx.Sound.Clank, _placePoint, 1.25f, -12f);
            Strike(_placePoint, Vector3.One * 0.35f, 4, attack: true);
        }
        else if (!OnBlock && OnPlace)
        {
            if (_placeHit is PoiPlaces.Hit ph) Places.Shot(ph, damage); // a hazard goes up, a faction's core is shot out
            WorkPlace();
            Strike(_placePoint, Vector3.One * 0.35f, 2);
        }
        else if (!OnBlock && _tell != null) { WorkTell(); Strike(_placePoint, Vector3.One * 0.4f, 3); }
        else if (!OnBlock && CutPlant(out Vector3 plant)) Strike(plant, Vector3.One * 0.3f, 2);
        else if (!OnBlock && HasTarget && Dig() is { } edit)
        {
            // The flash of lightning arcing over the ground being worked.
            Vector3 cell = new(Target.X + 0.5f, Target.Y + 0.5f, Target.Z + 0.5f);
            Strike(cell, Vector3.One * (0.45f + 0.25f * Tier.Radius), edit.Removed.Count > 0 ? 4 : 2);
        }
        else
        {
            // Into the air, or ground beyond the tool's reach: lightning and nothing else. In a town that's noticed.
            if (met) Fx.Impact(at, hit.Normal.ToGodot(), ImpactKind.Ground, lit: false);
            Strike(at, Vector3.One * 0.25f, met ? 2 : 0, attack: true);
            (Places.TownAt(eye) ?? Places.TownAt(at))?.Provoked(_survivor.WorldFeet);
        }
    }

    /// <summary>
    /// A person in front: the arc jumps to them, chips a little damage and stuns them in their flinch for a
    /// moment (a hit like any other to them: they cry out, remember it, and their people take it badly).
    /// </summary>
    void Zap(Town.Person p, Vector3 at, Vector3 dir)
    {
        Town t = p.Town;
        Zapped++;
        t.Hit(p, at, dir, 0.7f, BodyEnd.Fall);
        float was = p.Health.Current;
        t.Struck(p, Bolt.PersonDamage, GalHack.Arms.DamageClass.Energy, _user);
        if (p.Health.Current < was) Bio();
        if (t.Stun(p, Bolt.StunSeconds, Bolt.RestunSeconds)) Stunned++;
        Arms.Confirm(_user, p.Dead);
        Arms.Sounds.Play(CombatSound.Flesh, at, 1.1f, -4f);
        Fx.Impact(at, -dir, ImpactKind.Creature, lit: false);
        Strike(at, new Vector3(0.22f, 0.45f, 0.22f), 4, attack: true);
    }

    /// <summary>The same for one of the wild's people: chipped, stunned in their flinch, and they react as hit.</summary>
    void Zap(Creature c, Vector3 at, Vector3 dir)
    {
        Zapped++;
        Hurt(c, Bolt.PersonDamage);
        c.HitHeavy = 0.7f;
        if (c.Stun(Bolt.StunSeconds, Bolt.RestunSeconds)) Stunned++;
        CreatureHit?.Invoke(c);
        CreatureStruck?.Invoke(c, at, dir);
        Fx.Impact(at, -dir, ImpactKind.Creature, lit: false);
        Strike(at, new Vector3(0.22f, 0.45f, 0.22f), 4, attack: true);
    }

    /// <summary>
    /// A dead body in the blast's way (anyone's but the sleeper's own, which the aftermath keeps): it's gone,
    /// for one biomass, and what it had comes into the bag; what can't fit stays on it, so it's in a bag
    /// where the body lay (owner).
    /// </summary>
    bool Harvest(Vector3 eye, Vector3 dir, float reach)
    {
        if (Body(eye, dir, reach, out _) is not { } owner) return false;
        Vector3 at = Carcass.At(Zone, owner);
        Carcass.Take(Zone, owner, (id, n, spent) => n - _pack.Add(id, n, spent)[id]);
        Strike(at + Vector3.Up * 0.3f, new Vector3(0.5f, 0.3f, 0.5f), 4, attack: true);
        Bio();
        return true;
    }

    /// <summary>A blast into a creature, wild person or Husk: one biomass if it took any harm.</summary>
    void Hurt(Creature c, float amount)
    {
        float was = c.Health;
        Zone.Wildlife.Damage(c, amount, _user);
        if (c.Health < was) Bio();
    }

    /// <summary>A blast that hurt a person or an animal gives one biomass, whole (owner).</summary>
    void Bio()
    {
        Give(Biomass, 1);
        Said?.Invoke($"+1 {Zone.Data.Items.Item(Biomass).Name}", Tones.Good);
    }

    public const string Biomass = "biomass";

    /// <summary>The hit points one blast takes off whatever it is on: so many a second, over the shot interval, by the tool's tier.</summary>
    float BlastWear => Bolt.BlockPerSecond * _rules.ShotInterval * Tier.Shot;

    /// <summary>The hit points of a deco piece (a piece with none stated takes 120).</summary>
    static float DecoHp(string piece) => Decor.Shared.Catalogue.Piece(piece).Hp is > 0 and var hp ? hp : 120f;

    /// <summary>
    /// A structure's block or a piece set on it, by whose core holds it (what it gives is <see cref="GalHack.Items.Bridge.BuildingBridge"/>'s
    /// one rule): ours comes away at once; any other is worn away at the one slow pace (owner, 23 Dec) for the components left in it. On no core (a
    /// wreck's) it is worked through the hit points it has left, and then comes apart; on anyone else's it takes the harm, arcs
    /// crawling over it, and gives up its components as its hit points go, a piece set on it all at the end.
    /// </summary>
    void Blocks(Slice.Vessels.Vessel v, SInt3 cell, Vector3 at, Vector3 normal)
    {
        GalHack.Structures.Structure s = v.Structure;
        if (!s.TryGetBlock(cell, out SInt3 anchor, out GalHack.Structures.Block b)) return;
        float size = s.Grid.CellSize;
        Vector3 centre = v.ToWorld(PhysicsSandbox.Bridges.StructureBridge.BlockCenter(s, anchor, b));
        if (s.Claim == Claim.None)
        {
            _suit.Worked();
            Fx.Impact(at, normal, ImpactKind.Block, v.Drawn, lit: false);
            Strike(centre, Vector3.One * size * 0.5f, 3);
            bool through = Builder.TargetVessel == v && Builder.AimedDeco() is { } piece
                ? (piece.Worn += BlastWear) >= DecoHp(piece.Piece)
                : (v.Hits.Worked[anchor] = v.Hits.Worked.GetValueOrDefault(anchor) + BlastWear) >= b.Hp;
            if (through) Builder.TakeDown(v, cell);
            return;
        }
        if (s.Claim.Ours)
        {
            Strike(centre, Vector3.One * size * 0.5f, 3);
            int before = Builder.TakenDown, decos = v.Decos.Count;
            Builder.TakeDown(v, cell);
            if (Builder.TakenDown > before || v.Decos.Count < decos) TakenWhole++;
            return;
        }
        float amount = BlastWear, max = s.StatsOf(b).MaxHp, dealt = MathF.Min(b.Hp, amount);
        var got = new SortedDictionary<string, int>(StringComparer.Ordinal);
        if (Builder.AimedDeco() is { } deco && Builder.TargetVessel == v)
        {
            // A piece set on it: worn the same, and it comes away as a piece does.
            if ((deco.Worn += amount) >= DecoHp(deco.Piece)) Builder.RemoveDecoNear(v);
        }
        else
        {
            v.Hits.Shot(cell, at.ToNumerics(), normal.ToNumerics(), amount, GalHack.Structures.DamageType.Energy, wear: true);
            if (max > 0f && dealt > 0f)
                foreach (var (id, n) in GalHack.Items.Bridge.BuildingBridge.BillOf(Zone.Data.Items, s, b))
                    Earn(id, n * dealt / max, got);
        }
        Extracted++;
        Fx.Impact(at, normal, ImpactKind.Block, v.Drawn, lit: false);
        Strike(centre, Vector3.One * size * 0.5f, 5, attack: true);
    }

    /// <summary>
    /// One pulse landing, whatever it is on. The Sleeper tool's is a bolt from the barrel tip to the point, arcs crawling over a box
    /// of this half-size about it, the flash, the crackle and the thunder; a drill throws none of it, its work drawn and heard all the while it
    /// runs (<see cref="Run"/>). An attack is heard far (wildlife turns to look); gathering is quieter.
    /// </summary>
    void Strike(Vector3 to, Vector3 half, int arcs, bool attack = false)
    {
        // One event a pulse: drawn, counted and shaken together.
        Shots++;
        Shook?.Invoke(attack ? 1f : Bolt.GatherShakeShare);
        if (Tier.Work == ToolWork.Lightning) Flash(to, half, arcs, attack);
        else if (Tier.Work == ToolWork.Touch) Chip();
        if (!attack) return; // (gathering works the suit itself)
        _suit.Worked();
        Zone.Wildlife.Noise(_survivor.WorldEye(), ShotHeard);
    }

    /// <summary>What the rollers throw off where they bite, in the colour of what they are on, for all to see: chips, and a little dust with them. (A body bleeds.)</summary>
    void Chip()
    {
        if (Met is not { Flesh: false } on) return;
        Color of = ChipsOf(on);
        Debris.Chips(on.At, on.Normal, of);
        Debris.Puff(on.At + on.Normal * 0.05f, of.Lerp(Colors.White, 0.3f), 0.3f); // (dust is paler than what it is off)
    }

    Color ChipsOf(in Meeting on)
    {
        if (on.Ground && HasTarget) return Zone.Planet.GroundColor(Zone.Planet.Terrain.Material(Target) is var m && m != CellMaterial.Air ? m : CellMaterial.Rock, on.At);
        if (on.Plant is { } plant) return Zone.SpeciesOf(plant.Plant) is { } kind ? new Color(kind.Bark.R, kind.Bark.G, kind.Bark.B) : Zone.Grit(plant.Root);
        if (on.On is { } v)
        {
            GalHack.Structures.Structure s = v.Structure;
            if (s.TryGetBlock(on.Cell, out _, out GalHack.Structures.Block b)) return GalHack.Structures.Presentation.ChunkMesher.Rgb(s.Palette[b.Paint[GalHack.Structures.Dir.PosY]].Base);
        }
        return new Color(0.55f, 0.52f, 0.48f);
    }

    void Flash(Vector3 to, Vector3 half, int arcs, bool attack)
    {
        Color blue = ShotFx.LightningBlue;
        Fx.Lightning(Muzzle, to, blue, Bolt);
        if (arcs > 0) Fx.ArcOver(to, half, blue, arcs, Bolt);
        float pitch = 0.9f + 0.2f * _pitch.Float();
        Arms.Sounds.Play(CombatSound.Crackle, to, pitch, attack ? 0f : -6f);
        double now = Time.GetTicksMsec() / 1000.0;
        if (now - _thunderAt >= Bolt.ThunderGap)
        {
            _thunderAt = now;
            Arms.Sounds.Play(CombatSound.Thunder, Muzzle(), pitch, attack ? 0f : -8f, loud: attack);
        }
    }

    // ---- Repair: the green cone ------------------------------------------------------------------

    /// <summary>
    /// Repair held: the green cone shows, and the damaged block the look is on fills back up at the data's
    /// rate (hit points a second), paid for as it goes, in proportion to its bill, from the bag, else the
    /// core's storage; let go and it stops where it is. A destroyed block in the cone comes back at a low
    /// share of its hit points and fills the same way. It harms nothing.
    /// </summary>
    void Mend(float dt)
    {
        SliceRules.RepairRules r = _rules.Repair;
        Fx.RepairCone(Muzzle, _survivor.WorldLook, r.Range, r.Angle);
        bool pulse = _cooldown <= 0f;
        if (pulse)
        {
            _cooldown = r.Interval;
            Arms.Sounds.Play(CombatSound.Mend, Muzzle(), 0.95f + 0.1f * _pitch.Float(), -10f);
        }
        Vector3 eye = _survivor.WorldEye(), dir = _survivor.WorldLook();
        if (Zone.Look(_survivor, r.Range, Mask.Work, out LookHit look) && look.OnBlock
            && look.Vessel.Structure.TryGetBlock(look.Cell, out SInt3 anchor, out GalHack.Structures.Block b) && b.Hp < look.Vessel.Structure.StatsOf(b).MaxHp - 0.01f)
        {
            Slice.Vessels.Vessel v = look.Vessel;
            float max = v.Structure.StatsOf(b).MaxHp, gain = MathF.Min(r.Rate * dt, max - b.Hp);
            if (Pay(_mending.Mend(v, anchor, b, gain, Stores(v), out bool took), took) == null)
            {
                string lacks = Zone.Data.Items.Describe(_mending.Lacks(v, anchor, b, gain, Stores(v)), 3);
                LastMend = $"short of {lacks} for {anchor}";
                if (pulse) Said?.Invoke($"REPAIR · {lacks} NEEDED", Tones.Caution);
                return;
            }
            LastMend = $"mending {anchor}";
            if (b.Hp + gain >= max - 0.01f) Repaired++;
            return;
        }
        LastMend = look.OnBlock ? $"whole {look.Cell}" : "no block";
        if (!pulse) return;
        // A destroyed block in the cone, nearest the look first: back at a low share, to fill from there.
        float cos = MathF.Cos(Mathf.DegToRad(r.Angle));
        string why = null;
        foreach (var (v, cell, fallen) in FallenInCone(eye, dir, r.Range, cos))
        {
            if (v.Structure.Has(cell)) { v.Hits.Fallen.Remove(cell); continue; }
            float hp = v.Structure.StatsOf(fallen).MaxHp * r.RestoreShare;
            byte lot = v.Structure.LotAt(cell, hp);
            Bill due = _mending.RestoreBill(v, cell, fallen, lot, r.RestoreShare);
            if (_mending.Holding(due, Stores(v)) is not SharedStorage from) { why = $"REPAIR · {Zone.Data.Items.Describe(due, 3)} NEEDED"; continue; }
            why = Builder.Restore(v, cell, fallen, hp, lot);
            if (why != null) continue;
            Pay(from, !due.IsEmpty && from.TryTake(due));
            v.Hits.Fallen.Remove(cell);
            Restored++;
            return;
        }
        if (why != null) Said?.Invoke(LastMend = why, Tones.Caution);
    }

    /// <summary>Mending and what it costs (shared with a mining laser's repair beam).</summary>
    readonly Mending _mending;

    /// <summary>Where the repair cone pays from: the bag, else the core's storage.</summary>
    SharedStorage[] Stores(Slice.Vessels.Vessel v) => new[] { _pack.Storage, v.Storage };

    /// <summary>The store a mend paid from, the bag's grid set straight when something left the bag.</summary>
    SharedStorage Pay(SharedStorage from, bool took)
    {
        if (took && from == _pack.Storage) _pack.Grid.Reconcile();
        return from;
    }

    /// <summary>Destroyed blocks of structures about, inside the cone, nearest the look's line first.</summary>
    List<(Slice.Vessels.Vessel, SInt3, GalHack.Structures.Block)> FallenInCone(Vector3 eye, Vector3 dir, float range, float cos)
    {
        var found = new List<(float, Slice.Vessels.Vessel, SInt3, GalHack.Structures.Block)>();
        foreach (Slice.Vessels.Vessel v in Zone.Vessels)
            foreach (var (cell, b) in v.Hits.Fallen)
            {
                Vector3 to = v.ToWorld(PhysicsSandbox.Bridges.StructureBridge.BlockCenter(v.Structure, cell, b)) - eye;
                float d = to.Length();
                if (d > range + 0.5f || d < 1e-3f || to.Dot(dir) / d < cos) continue;
                found.Add((1f - to.Dot(dir) / d, v, cell, b));
            }
        found.Sort((x, y) => x.Item1.CompareTo(y.Item1));
        return found.Select(f => (f.Item2, f.Item3, f.Item4)).ToList();
    }
}


