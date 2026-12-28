using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using Godot;
using PoiGenerator.Gen;
using Slice.Player;
using Slice.Surface;
using Wildlife;
using PInt3 = PoiGenerator.Gen.Int3;
using PNav = PoiGenerator.Gen.NavGrid;

namespace Slice.Places;

/// <summary>
/// A lived-in place's people, kept very simple (the owner: "just give the impression of going
/// about doing things"). From the generator's townsfolk data: vendors man their stalls, workers
/// work, guards hold their posts and walk short beats, rushers hurry between far spots,
/// wanderers amble to near ones and sit or chat in pairs; at night everyone but the guards goes
/// home to bed or a seat by their spot. The place's mood decides how they take you: peaceful, wary (the guards watch you) or
/// hostile (the guards shoot, after taking aim where you can see it). Shooting in a peaceful
/// place turns it hostile and its people flee to cover. Its animals are wildlife's domestic kinds
/// (working beasts and stock only where the tech is low, stock on farms, pets anywhere); wildlife
/// keeps out of the town, the guards cull strays, and outside the town a predator may take one of
/// its people. Bodies come from the bestiary: each person is rolled for this world, this place and
/// their job, walks on real legs, and from a distance is one cheap mesh.
/// </summary>
public sealed partial class Town : IKeeper
{
    public PlaceMemory Memory;
    public Townsfolk Data;
    public readonly List<Person> People = new();
    /// <summary>Paths between linked spots (worked out once), in local cells' walk points.</summary>
    readonly Dictionary<(int, int), List<Vector3>> _paths = new();
    PNav _nav;
    /// <summary>The place's furniture and clutter as it really stands (null: the old whole-cell rule, tests only).</summary>
    Wildlife.PartSet _parts;
    /// <summary>The same without the doors' leaves: what routes are worked out on (doors are opened on the way).</summary>
    Wildlife.PartSet _fixed;
    int[] _homes;
    string _tech;

    Place _place;
    PoiPlaces _places;
    Node3D _view;
    Settlement _settlement;
    readonly List<(Creature Creature, DomesticKind Kind, Vector3 Pen)> _animals = new();
    readonly Rng _rng;

    /// <summary>Shots the guards have fired at you, and their aims shown before each (tests).</summary>
    public int GuardShots { get; private set; }
    public int GuardAims { get; private set; }

    /// <summary>The Sleepers' record, which holds this place's standing with them.</summary>
    readonly FactionRecord _faction;

    /// <summary>Its world's key, which its people's and animals' IDs are made under (default for a bare test's town).</summary>
    Slice.Game.WorldKey _world;

    Town(PlaceMemory m, Townsfolk data, FactionRecord sleepers, ulong seed)
    {
        Memory = m;
        Data = data;
        _faction = sleepers;
        _rng = new Rng(seed);
    }

    public sealed partial class Person : IHost
    {
        /// <summary>Their ID: from their town's place and their slot among its people (<see cref="Slice.Game.Roll.Person"/>); 0 for a test's walker.</summary>
        public ulong Id;
        /// <summary>Seized by a Husk and turned: one of them now, out in the wild sim; this one is gone.</summary>
        public bool Gone;
        /// <summary>A silent carrier: the worms are in them, and nothing shows until they are alone with someone (<see cref="Carriers"/>).</summary>
        public bool Carrier;
        Species IHost.Body => Looks;
        void IHost.Taken()
        {
            Gone = true;
            Health.Current = 0f;
            if (View != null) View.Visible = false;
        }

        public Town Town;
        public CitizenSpawn Spawn;
        public string Role => Spawn.Role;
        public Vector3 Pos;                // local feet
        /// <summary>Which way they face, and how fast they are turning (eased: Town.Turn).</summary>
        public float Yaw, Spin;
        /// <summary>Walking, the gap left to someone ahead going their way, m (Town.Space; MaxValue: nobody).</summary>
        public float Clear = float.MaxValue;
        public int Spot, Home;
        /// <summary>The spot they are bound for while its way is worked out on a worker (-1: none).</summary>
        public int Asked = -1;
        public List<Vector3> Path;
        public int Step;
        public float Wait, Speed = 1.3f, Hurt, Aim = -1f, Cooldown;
        /// <summary>How fast they mean to go now (they ease into it; their stride keeps to how they really go, <see cref="Rig.Pace"/>), how far down into a seat; time since their last full update.</summary>
        public float Now, Seated, Saved;
        /// <summary>Who they are, how they stand, and what draws them (once near enough to have been built).</summary>
        public Species Looks;
        public HumanRig Rig;
        /// <summary>What the body was last posed from.</summary>
        public Gesture Posed;
        /// <summary>How long the next round has waited for the weapon to come onto its mark, and how far off the mark the last round left, degrees.</summary>
        public float AimHeld, LastOff;
        public PersonView View;
        public Figure Figure => Looks.Figure;
        /// <summary>How far over they have gone (the dead), how far their rifle is up, how far bent to work.</summary>
        public float Down, Raised, Bent;
        public bool Laid;
        /// <summary>Their nerve (set once), and when they act on the latest upset: nobody reacts on the same instant.</summary>
        public float Nerve = 0.5f, ReactAt = -1f;
        public bool Reacted = true;
        /// <summary>Their meshes, worked out ahead on a worker.</summary>
        public PersonView.Ready Ready;
        /// <summary>What their body is saying, how far into it (eased), how long it holds at least, and what's next.</summary>
        public BodyAct Act, Wanted;
        public float ActAmount, ActHeld;
        /// <summary>Greeted you on this approach; aimed at (with hysteresis); you were close last tick.</summary>
        public bool Greeted, Covered, Close;
        public float StartleFor;
        /// <summary>Gesture changes, and those that came back within a second (tests: there should be none).</summary>
        public int ActChanges, Flickers;
        public float LastChange = -9f;
        public BodyAct Before;
        public float HeadYaw;
        public bool Sitting, Fleeing;
        /// <summary>In a seat, or up out of it and not yet clear of it (and of the table it was drawn up to).</summary>
        public bool GettingUp;
        /// <summary>How long they have been held where they stood by the furniture.</summary>
        public float Blocked;
        /// <summary>For how long their line of fire is to be picked clear of bodies too (someone stood in it).</summary>
        public float Masked;
        /// <summary>Making headway on their way (Town.Headway): where they last got a quarter metre on from, and how long since.</summary>
        public Vector3 ProgressAt;
        public float StuckFor;
        /// <summary>Held up on this way and stepped aside for it once already: next time held, another way (Town.Headway).</summary>
        public bool Held;
        /// <summary>Frightened: the spot they make for to get in (their own home unless what frightened them is that way), and where it was, when last seen (local).</summary>
        public int Refuge = -1;
        public Vector3 FleeFrom;
        public float FleeAt = -999f;
        /// <summary>In bed for the night (lying on it), and how far down into it.</summary>
        public bool Asleep;
        public float Slept;
        /// <summary>Far enough from you that their day is kept as a schedule, not walked.</summary>
        public bool Far;
        /// <summary>The spot they last left (a seat they are getting up out of).</summary>
        public int Left = -1;
        /// <summary>The seat they sat down in and haven't yet got up out of (-1: none).</summary>
        public int Seat = -1;
        /// <summary>Their job (from the generator), which sets their day; bent to a task where they are.</summary>
        public PersonRole Job;
        public bool Working;
        /// <summary>A scavenger's trip out of town under way, walked on the land the whole time (Town.Runs); null at home.</summary>
        public ScavRun Run;
        /// <summary>A bundle of what they found on their back (home from a run, till bed), and its model.</summary>
        public bool Laden;
        public Node3D Sack;
        /// <summary>At a checkpoint or a post: how long they've had you halted, and whether their gun is on you (never fired outside a hostile place).</summary>
        public float Halt;
        public bool Holding;
        /// <summary>A creature they're dealing with; how long they keep fighting it once it no longer calls for a fight, how long they're scared off, keeping wide of one or waving one away; whether they're working stock.</summary>
        public Creature Threat;
        public float Facing, ScaredFor, AvoidFor, ShooFor;
        public bool Herding;
        /// <summary>Their answer to your gesture (from when, for how long), and where they've been shown to look.</summary>
        /// <summary>You robbed them (they remember); a guard on your trail after a robbery, for how long.</summary>
        public bool Robbed;
        /// <summary>Their own mood (see Town.Mood.cs).</summary>
        public Feeling Feel = new();
        /// <summary>Waiting a moment for someone to pass (a doorway); how long since you last pushed them.</summary>
        public float Yield, ShovedFor;
        /// <summary>When a vessel last hit them (clock).</summary>
        public float StruckAt = -9f;
        /// <summary>How long you've been leaning on them.</summary>
        public float PressFor;
        public float Pursue;
        public BodyAct Answer;
        public float AnswerAt, AnswerFor, LookFor;
        public Vector3 LookAt;
        public Person Partner;
        public Health Health { get; } = new(60f);
        public bool Dead => Health.Current <= 0f;

        // As wildlife sees them (the frame of the patch the town stands in): hunted only outside the town.
        public string Name => $"{Spawn.Role}";
        public Vector3 Position => Town._life == null ? Pos : Town._life.PatchLocal(Town.World(Pos));
        public Vector3 Forward => new(-MathF.Sin(Yaw), 0, -MathF.Cos(Yaw));
        public bool Attackable => !Dead;
        public float ThreatScale => 1f;
    }

    /// <summary>One of a town's people a sim's creature has hold of or goes for: as the patch sees them, or as a place's own sim does (<see cref="HostFrame"/>).</summary>
    public static Person Of(ITarget t) => t switch { Person p => p, FrameTarget { Inner: Person p } => p, _ => null };

    /// <summary>
    /// A place's town (worker-safe), or null where nobody lives: walking routes worked out once round the room dressing. Its rolls come
    /// from <paramref name="seed"/> (in play, the world's <see cref="Slice.Game.Seeds.Seed"/> for the place); its people's and
    /// animals' IDs from <paramref name="world"/>'s.
    /// </summary>
    public static Town For(PlaceMemory m, FactionRecord sleepers, ulong seed, PlanetSurface.World.PlanetWorld planet = null, Slice.Game.WorldKey world = default)
    {
        Townsfolk data = m.Inst.Townsfolk;
        if (data == null || data.People.Count == 0 || data.Spots.Count < 2) return null;
        var town = new Town(m, data, sleepers ?? throw new ArgumentNullException(nameof(sleepers)), seed) { _world = world };
        town._tech = m.Inst.Layout.Variant?.Tech is { Length: > 0 } t ? t : m.Inst.Family.Tags.Contains("settlement") ? "low" : "mid";
        town._nav = GalHack.Testing.AllocMeter.Measure("   town's walking grid", () => Place.FootNavOf(m, planet));
        town._lifts = Place.LiftDoors(m);
        GalHack.Testing.AllocMeter.Measure("   town's parts and ways", () =>
        {
            town._parts = PlaceParts.Of(m);
            town._fixed = PlaceParts.Fixed(m);
            town._ways = DoorWays.Of(m);
            town.Passages(m);
        });
        m.Bodies.Add(town.BodiesNear);
        GalHack.Testing.AllocMeter.Measure("   town's furniture", () => town.Furnish(m));
        GalHack.Testing.AllocMeter.Measure("   town's routes", () => { foreach (var (a, b) in data.Links.Concat(data.Routes)) town.PathBetween(a, b); });
        town._homes = town.Spots.Select((s, i) => (s, i)).Where(t => t.s.Tag == "home").Select(t => t.i).ToArray();
        // A place with no quarters of its own still has rooms with a roof: its people go in there for the night.
        if (town._homes.Length == 0)
            town._homes = town.Spots.Select((s, i) => (s, i)).Where(t => t.s.Tag != "bed" && t.s.Module >= 0 && t.s.Module < m.Inst.Layout.Modules.Count && m.Inst.Layout.Modules[t.s.Module].Kind == ModuleKind.Room).Select(t => t.i).ToArray();
        return town;
    }

    /// <summary>
    /// What a route is worked out over: the walking grid with its person's rule over the parts, the parts, and the same without the
    /// doors' leaves. The town's own (<see cref="Live"/>), or for a search on a worker the parts as they stood when it was asked for
    /// (<see cref="Searched"/>, <see cref="PartSet.Frozen"/>).
    /// </summary>
    readonly record struct RouteGround(PNav Nav, PartSet Parts, PartSet Fixed);

    RouteGround Live => new(_nav, _parts, _fixed);

    /// <summary>The ground a search on a worker reads: the parts frozen as they stand on this tick, the walking grid's rule over them.</summary>
    RouteGround Frozen()
    {
        PartSet fix = _fixed?.Frozen();
        if (fix == null) return new(_nav, _parts?.Frozen(), null);
        var (fits, passes) = Place.PersonRule(_nav, fix, _lifts);
        return new(_nav.With(fits, passes), _parts?.Frozen(), fix);
    }

    /// <summary>A lift's doors' cells, as the walking grid was made with them (<see cref="Place.LiftDoors"/>).</summary>
    HashSet<PInt3> _lifts;

    /// <summary>A cell's walking point: the middle of its floor (among furniture, where a body fits nearest it), or halfway up the stair or ramp standing in it.</summary>
    Vector3 Walk(PInt3 c) => Walk(c, Live);

    Vector3 Walk(PInt3 c, RouteGround on)
    {
        if (on.Nav != null && on.Nav.RampAt(c, out _)) return new(c.X + 0.5f, c.Y + 0.5f, c.Z + 0.5f);
        return (on.Fixed != null ? Place.PersonSpot(on.Fixed, Place.WallsOf(_nav), c) : null) ?? new Vector3(c.X + 0.5f, c.Y, c.Z + 0.5f);
    }

    /// <summary>
    /// A route's walking points: each cell's (<see cref="Walk"/>), and between two cells where furniture bars the
    /// straight way from one's point to the next's, the gap on the face between them it goes by.
    /// </summary>
    List<Vector3> Points(List<PInt3> cells) => Points(cells, Live);

    List<Vector3> Points(List<PInt3> cells, RouteGround on)
    {
        if (cells == null) return null;
        var path = new List<Vector3>(cells.Count);
        Func<int, int, int, bool> walls = on.Fixed != null ? Place.WallsOf(_nav) : null;
        for (int i = 0; i < cells.Count; i++)
        {
            Vector3 here = Walk(cells[i], on);
            if (i > 0 && walls != null && !on.Nav.RampAt(cells[i], out _) && !on.Nav.RampAt(cells[i - 1], out _))
            {
                PInt3 a = cells[i - 1], b = cells[i];
                if (on.Fixed.Link(new Vector3I(a.X, a.Y, a.Z), path[^1], new Vector3I(b.X, b.Y, b.Z), here, PlaceParts.PersonRadius, PlaceParts.PersonHeight, walls, PlaceParts.PersonRadius, out Vector3[] vias))
                    path.AddRange(vias);
            }
            path.Add(here);
        }
        return Pulled(path, on);
    }

    /// <summary>
    /// The place's doorways, ways out and openings between its parts, and the part (or two) each cell is in (-1: none): a
    /// straightened way stays within a part, and keeps a point of its own in each passage it goes through.
    /// </summary>
    HashSet<PInt3> _passages;
    Dictionary<PInt3, (int A, int B)> _modules;

    void Passages(PlaceMemory m)
    {
        _passages = new HashSet<PInt3>(m.Inst.Layout.Doorways.SelectMany(d => d.Cells).Concat(m.Inst.Layout.ExitCells));
        foreach (var (a, b) in RoomDecor.Openings(m.Inst)) { _passages.Add(a); _passages.Add(b); }
        _modules = new Dictionary<PInt3, (int, int)>();
        foreach (PlacedModule mod in m.Inst.Layout.Modules)
            foreach (PInt3 c in mod.Cells)
                _modules[c] = _modules.TryGetValue(c, out var was) ? (was.A, was.B < 0 ? mod.Index : was.B) : (mod.Index, -1);
    }

    /// <summary>Whether two cells are in a part of the place together (or both in none).</summary>
    bool OnePart(PInt3 a, PInt3 b)
    {
        (int A, int B) x = _modules.TryGetValue(a, out var pa) ? pa : (-1, -1), y = _modules.TryGetValue(b, out var pb) ? pb : (-1, -1);
        return x.A == y.A || x.A >= 0 && x.A == y.B || x.B >= 0 && (x.B == y.A || x.B == y.B);
    }

    /// <summary>How many of a route's points ahead are looked along for a straight way to.</summary>
    const int PullReach = 10;

    /// <summary>
    /// A route's points pulled straight (owner: "npc's can get really twitchy when figuring out which way to path"): the grid's
    /// way goes cell by cell, a staircase across open floor that turned them a quarter turn every metre or so. Walked, it is a
    /// straight line from each point kept to the farthest a few ahead a body gets to straight: on the one floor, clear of the
    /// walls and the furniture, and never through a doorway or onto a stair but at a point of its own.
    /// </summary>
    List<Vector3> Pulled(List<Vector3> path, RouteGround on)
    {
        if (path.Count < 3 || on.Nav == null) return path;
        var kept = new List<Vector3>(path.Count) { path[0] };
        for (int i = 0; i < path.Count - 1;)
        {
            int j = i + 1;
            // (The first step and the last, out of a seat or a bed and into one, are walked as they lie.)
            if (i > 0)
                for (int k = Math.Min(path.Count - 2, i + PullReach); k > i + 1; k--)
                    if (Shortcut(path[i], path[k], on)) { j = k; break; }
            kept.Add(path[j]);
            i = j;
        }
        return kept;
    }

    /// <summary>Whether a body walks straight from one point of a route to another (<see cref="Pulled"/>).</summary>
    bool Shortcut(Vector3 a, Vector3 b) => Shortcut(a, b, Live);

    bool Shortcut(Vector3 a, Vector3 b, RouteGround on)
    {
        if (MathF.Abs(a.Y - b.Y) > 0.05f) return false;
        Vector3 d = (b - a) with { Y = 0f };
        float len = d.Length();
        if (len < 1e-3f) return true;
        PInt3 ca = Cell(a), cb = Cell(b);
        if (!OnePart(ca, cb)) return false;
        const float R = PlaceParts.PersonRadius;
        for (float s = 0f; s <= len; s += 0.25f)
        {
            Vector3 q = a + d * (s / len);
            if (Cell(q) is var c && c != ca && c != cb && _passages.Contains(c)) return false;
            // (The body's width on the floor all the way: no wall's corner clipped between two cells.)
            for (int k = 0; k < 4; k++)
                if (Cell(q + new Vector3(k % 2 == 0 ? -R : R, 0f, k < 2 ? -R : R)) is var f && (!on.Nav.Standable(f) || on.Nav.RampAt(f, out _) || !OnePart(ca, f))) return false;
        }
        PartSet parts = on.Parts ?? on.Fixed; // (the clutter too: a way pulled straight never goes through what the body would be held off)
        return parts == null || parts.Sweep(a, b, PlaceParts.PersonRadius, PlaceParts.PersonHeight, walls: Place.WallsOf(_nav), wallRadius: PlaceParts.PersonRadius);
    }

    List<Vector3> PathBetween(int a, int b) => PathBetween(a, b, out _);

    /// <summary>The route between two spots: worked out once and kept; in play, a new one comes from a worker (<paramref name="pending"/> until then).</summary>
    List<Vector3> PathBetween(int a, int b, out bool pending)
    {
        pending = false;
        if (_paths.TryGetValue((a, b), out var p)) return p;
        if (_paths.TryGetValue((b, a), out var q))
        {
            // The way back is the way there walked the other way (from the spot's own point, to the other's).
            if (q == null) return _paths[(a, b)] = null;
            var back = Enumerable.Reverse(q).ToList();
            if ((At(a) - Walk(Spots[a].Cell)).LengthSquared() > 0.01f) back.RemoveAt(0);
            if (back.Count == 0 || (At(b) - back[^1]).LengthSquared() > 0.01f) back.Add(At(b));
            return _paths[(a, b)] = back;
        }
        if (!Searched(Spots[a].Cell, b, out List<Vector3> path)) { pending = true; return null; }
        return _paths[(a, b)] = path;
    }

    /// <summary>
    /// A route from a cell to a spot by the walking grid only (the dressing standing in, through the doors): where there is
    /// no way, nobody goes, never straight across through a wall, a floor or the furniture. Worker-safe.
    /// </summary>
    List<Vector3> Route(PInt3 from, int spot, RouteGround on)
    {
        PInt3 to = Spots[spot].Cell;
        List<PInt3> cells = on.Nav.Standable(from) && on.Nav.Standable(to) ? on.Nav.FindPath(from, to, 30000) : null;
        List<Vector3> path = Points(cells, on);
        if (path != null && (At(spot) - path[^1]).LengthSquared() > 0.01f) path.Add(At(spot));
        return path;
    }

    /// <summary>
    /// In play (<see cref="Stand"/>), routes not worked out yet are searched for on a worker: over a large place's walking
    /// grid, round its furniture, one search held a frame for 1.7 s. Whoever asked stands where they are until it comes, on its
    /// tick (<see cref="RouteLead"/>; T1.11), never when the worker is done.
    /// </summary>
    bool _searchAside;
    readonly Dictionary<(PInt3 From, int To), TickJob<List<Vector3>>> _searches = new();

    /// <summary>Ticks from a route, a scavenging run's plan or the townsfolk's roll asked for to the tick it is taken on.</summary>
    const int RouteLead = 60, PlanLead = 120, RollLead = 180, RollLeadNow = 30;

    /// <summary>The route from a cell to a spot if it is to hand (null: there is none), at once off play; false while a worker still looks.</summary>
    bool Searched(PInt3 from, int spot, out List<Vector3> path)
    {
        path = null;
        if (!_searchAside)
        {
            path = Route(from, spot, Live);
            return true;
        }
        if (!_searches.TryGetValue((from, spot), out var search))
        {
            // (On the parts as they stand on this tick: a door moved or a block broken while it searches never reaches it.)
            RouteGround on = Frozen();
            _searches[(from, spot)] = _places.Zone.Later(_ => GalHack.Testing.AllocMeter.Measure("town routes", () => Route(from, spot, on)), RouteLead, "a town's route");
            return false;
        }
        if (!search.Taken(_places.Zone.Tick)) return false;
        _searches.Remove((from, spot));
        if (search.Task.IsFaulted) _places.Zone.Fault($"a route in {Memory.Site.Name}", search.Task.Exception);
        else path = search.Task.Result;
        return true;
    }

    /// <summary>Up to <paramref name="most"/> routes between its spots not yet worked out, asked of a worker as play asks them (tests): how many.</summary>
    public int AskRoutes(int most)
    {
        int asked = 0;
        for (int a = 0; a < Spots.Count && asked < most; a++)
            for (int b = 0; b < Spots.Count && asked < most; b++)
                if (a != b && !_paths.ContainsKey((a, b)) && !_paths.ContainsKey((b, a)) && !_searches.ContainsKey((Spots[a].Cell, b)) && !Searched(Spots[a].Cell, b, out _)) asked++;
        return asked;
    }

    /// <summary>The routes asked of a worker and not yet taken: how many, how many of them are done, and how many threw (tests).</summary>
    public (int Out, int Done, int Threw) RoutesOut => (_searches.Count, _searches.Values.Count(s => s.Task.IsCompleted), _searches.Values.Count(s => s.Task.IsFaulted));

    /// <summary>Each route asked of a worker whose tick has come taken, as play takes it, a fault reported (tests).</summary>
    public void TakeRoutes()
    {
        foreach (var (from, spot) in _searches.Keys.ToList()) Searched(from, spot, out _);
    }

    /// <summary>Everyone, at their spots (once): each with a bed of their own for the night where the rooms have beds.</summary>
    void Populate()
    {
        if (People.Count > 0) return;
        for (int i = 0; i < Data.People.Count; i++)
        {
            CitizenSpawn s = Data.People[i];
            var p = new Person { Id = Slice.Game.Seeds.Seed(_world, Memory.Site.Id, Slice.Game.Roll.Person, i), Town = this, Spawn = s, Pos = At(s.Spot), Spot = s.Spot, Yaw = _rng.Float() * MathF.Tau };
            p.ProgressAt = p.Pos;
            p.Home = _homes.Length > 0 ? _homes.OrderBy(h => Spots[h].Cell.Manhattan(s.Cell)).First() : s.Spot;
            p.Speed = s.Gait switch { "hurry" => 3.0f, "amble" => 1.1f, "patrol" => 1.3f, _ => 1.3f };
            p.Wait = _rng.Float() * 6f;
            People.Add(p);
            Bed(p);
        }
    }

    /// <summary>What a tick of everyone in the town cost last time, ms.</summary>
    public float LastTickMs { get; private set; }

    /// <summary>The last frame's posing, ms (measurements).</summary>
    public float LastPoseMs { get; private set; }

    public Vector3 World(Vector3 local) => local + _origin;
    public Vector3 Local(Vector3 world) => world - _origin;

    // ---- Standing and sitting ---------------------------------------------------------------------


    /// <summary>The place's frame in the world (its origin, kept once it has stood: a scavenger out on a run walks in it with the place down).</summary>
    Vector3 _origin;

    /// <summary>The wild patch the town stands in (its area, its people as the open country's creatures see them, its animals): the one at its middle.</summary>
    LifePatch _life;

    public void Stand(Place place, PoiPlaces places)
    {
        _place = place;
        _places = places;
        _origin = place.WorldOrigin;
        Open();
        Register(places.Zone.Wildlife.PatchAt(Centre), null);
    }

    /// <summary>
    /// Everyone put at their spots, and who they are asked for on a worker as soon as the place's blocks are in: it stands up a piece a tick
    /// from then, so a town coming into view costs neither the frame nor the tick that takes them (<see cref="TakeRoll"/>) anything. What
    /// they're drawn with is worked out after it, on the clock. A place stood up at once, somebody being there, has them sooner.
    /// </summary>
    public void Roll(PoiPlaces places, bool now)
    {
        _places = places;
        Populate();
        if (People.Count == 0 || People[0].Looks != null || _rolling != null) return;
        WorldLife life = places.Zone.Wildlife.Life;
        _rolling = places.Zone.Later(_ => GalHack.Testing.AllocMeter.Measure("town roll", () => RollPeople(life)), now ? RollLeadNow : RollLead, "a town's roll");
    }

    /// <summary>The middle of the town's area, in the world.</summary>
    Vector3 Centre => World(Walk(Data.AreaCenter) with { Y = 0 });

    /// <summary>
    /// The town's own node in the zone, at the place's frame (not the place's: one of them out on a run is drawn, ticked and
    /// hunted with the place down), its ticker, and its ear on the wild patch.
    /// </summary>
    void Open()
    {
        if (_view != null) return;
        _view = new Node3D { Name = $"Townsfolk {Memory.Site?.Name}", Position = _origin };
        _places.AddChild(_view);
        _places.Towns.Add(this);
        _view.AddChild(new Ticker { Name = "Ticker", Town = this });
        WildlifePatch patch = _places.Zone.Wildlife;
        patch.Swapped += OnSwapped;
        patch.Bitten += OnBitten;
        patch.Died += OnDied;
    }

    /// <summary>The town's node gone with nobody of it out on the land (the place down, the last one back).</summary>
    void Close()
    {
        if (_view == null) return;
        WildlifePatch patch = _places.Zone.Wildlife;
        patch.Swapped -= OnSwapped;
        patch.Bitten -= OnBitten;
        patch.Died -= OnDied;
        DropSolids();
        foreach (Person p in People) (p.View, p.Holder, p.Model) = (null, null, null);
        _places.Towns.Remove(this);
        _view.QueueFree();
        _view = null;
    }

    public void Sit(Place place)
    {
        Leave(_life);
        _animals.Clear();
        _place = null;
        if (!People.Any(p => p.Run != null)) { Close(); return; }
        // Out on the land, a scavenger stays as they are; those at home go with the place.
        foreach (Person p in People)
        {
            if (p.Run != null || p.View == null) continue;
            if (_solids.Remove(p, out Solid s)) GiveSolid(s);
            p.View.QueueFree();
            (p.View, p.Holder, p.Model) = (null, null, null);
        }
    }

    /// <summary>The town out of its patch's sim as its place sits down: its area, its people at home, its animals, and its beasts kept out in the open.</summary>
    void Leave(LifePatch was)
    {
        if (was == null) return;
        WildSim sim = was.Sim;
        sim.Settlements.Remove(_settlement);
        foreach (Person p in People) if (p.Run == null) sim.Targets.Remove(p);
        foreach (var a in _animals) sim.Remove(a.Creature);
        // Beasts kept out in the open go with the town and come back with it (those of the place's own sim stay there with it).
        foreach (Creature c in sim.Creatures) if (c.Keeper == this) { sim.Remove(c); _kennelled = false; }
        sim.StrayEntered -= OnStray;
    }

    /// <summary>The town in a patch's sim: its area (wildlife keeps out), its people (hunted only outside it), its animals (from the patch it was in, where they stood).</summary>
    void Register(LifePatch now, LifePatch was)
    {
        _life = now;
        if (now == null) return;
        WildSim sim = now.Sim;
        WildlifePatch patch = _places.Zone.Wildlife;
        _settlement = sim.AddSettlement(Memory.Site.Name, now.PatchLocal(Centre), Data.AreaRadius);
        sim.StrayEntered += OnStray;
        foreach (Person p in People)
            if (!p.Dead && !sim.Targets.Contains(p)) sim.Targets.Add(p);
        var before = _animals.ToList();
        _animals.Clear();
        if (before.Count > 0)
        {
            // Across a patch swap the animals come with their pens, where they stood.
            foreach (var (c, kind, pen) in before)
            {
                if (c.Dead || c.Removed) continue;
                Vector3 at = c.Position + was.Origin - now.Origin;
                _animals.Add((sim.SpawnDomestic(c.Species, at, now.PatchLocal(pen), c.PenRadius, c.Owner, c.Born), kind, pen)); // the same one, by its ID
            }
            return;
        }
        // Each one's ID from the town's place and its slot among its animals.
        sim.Generate(k => Slice.Game.Seeds.Seed(_world, Memory.Site.Id, Slice.Game.Roll.Kept, k), () => Kennel(sim, patch.Life, now));
    }

    /// <summary>The town's animals put down in their pens, in the patch it stands in, the first time.</summary>
    int Kennel(WildSim sim, WorldLife life, LifePatch now)
    {
        int n = 0;
        foreach (var (kindName, cell) in Data.Animals)
        {
            DomesticKind kind = kindName switch { "stock" => DomesticKind.Stock, "working" => DomesticKind.Working, "pet" => DomesticKind.Pet, _ => DomesticKind.None };
            // Working beasts only where the tech is low; stock where it is low or on a farm; pets anywhere.
            if (kind == DomesticKind.None || kind == DomesticKind.Working && _tech != "low"
                || kind == DomesticKind.Stock && _tech != "low" && !Memory.Inst.Family.Tags.Contains("farm")) continue;
            Species s;
            try { s = life.Domestic(kind, n++); }
            catch (Exception e) { _places.Zone.Fault($"rolling {Memory.Site.Name}'s {kind} animals", e); continue; } // (the farm keeps its other kinds)
            Vector3 pen = World(Walk(cell));
            int count = kind == DomesticKind.Stock ? 3 : 1;
            for (int i = 0; i < count; i++)
            {
                Vector3 at = pen + new Vector3(i * 1.5f - 1.5f, 0, (i % 2) * 1.2f);
                ITarget owner = kind == DomesticKind.Pet ? People.FirstOrDefault(p => p.Home == Spots.FindIndex(sp => sp.Cell == cell)) : null;
                _animals.Add((sim.SpawnDomestic(s, now.PatchLocal(at), now.PatchLocal(pen), kind == DomesticKind.Stock ? 5f : 3f, owner), kind, pen));
            }
        }
        return _animals.Count;
    }

    /// <summary>The patches were laid out again: the town moves into the patch at its middle now, if that is another.</summary>
    void OnSwapped()
    {
        WildlifePatch patch = _places.Zone.Wildlife;
        LifePatch now = patch.PatchAt(Centre), was = _life;
        if (now == was) return;
        Settlement settled = _settlement;
        var animals = _animals.ToList();
        if (_place != null) Register(now, was);
        else
        {
            _life = now;
            if (now != null)
                foreach (Person p in People) if (p.Run != null && !p.Dead && !now.Sim.Targets.Contains(p)) now.Sim.Targets.Add(p); // (out on the land with the place down: hunted there still)
        }
        if (was == null) return;
        was.Sim.StrayEntered -= OnStray;
        // A patch let go is gone with all it held; one still there lets go of the town's area, people and animals.
        if (!patch.Patches.Contains(was)) return;
        was.Sim.Settlements.Remove(settled);
        foreach (Person p in People) was.Sim.Targets.Remove(p);
        foreach (var a in animals) was.Sim.Remove(a.Creature);
    }

    /// <summary>A wild creature got in: the nearest guard deals with it.</summary>
    void OnStray(Creature c, Settlement town)
    {
        if (town != _settlement) return;
        if (c.Species.Husk || CrossReactions.People(c.Species) || c.Keeper != null) return; // a Husk, or people, are met by temper and nerve: fought, fled, barricaded against or let by (Town.Reactions); a kept beast is its people's
        Person guard = People.Where(p => p.Role == "guard" && !p.Dead).OrderBy(p => (p.Position - c.Position).LengthSquared()).FirstOrDefault();
        _life.Sim.CullStray(c, guard);
        Culled++;
    }

    /// <summary>Strays the guards have culled (tests).</summary>
    public int Culled { get; private set; }

    /// <summary>A sleeper killed something dangerous at their door: they're glad of it.</summary>
    void OnDied(Creature c, ITarget killer)
    {
        if (SleeperTarget.Of(killer) is not { } by || !(c.Species.Husk || CrossReactions.Danger(c.Species) || Foe(c))) return;
        if (_place != null && Covers(_places.Zone.Wildlife.WorldOf(c)) || _place != null && (Local(_places.Zone.Wildlife.WorldOf(c)) - Walk(Data.AreaCenter)).Length() < Data.AreaRadius + 25f) Did(Deed.Help, by.Body.WorldFeet);
    }

    /// <summary>A creature went for one of the town's people (outside the town, where they can be hunted).</summary>
    void OnBitten(AttackEvent e)
    {
        if (e.Target is not Person p || p.Town != this || !e.Hit) return;
        Harmed(e.Creature);
        p.Health.Current -= e.Damage * 0.6f;
        if (p.Dead) Fall(p);
    }

    // ---- The routine ------------------------------------------------------------------------------

    /// <summary>Steps the town's people once a physics tick while the place stands.</summary>
    sealed partial class Ticker : Node
    {
        public Town Town;
        public override void _PhysicsProcess(double delta)
        {
            long from = System.Diagnostics.Stopwatch.GetTimestamp();
            Town.Tick((float)delta);
            Town.LastTickMs = (float)System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds;
        }

        public override void _Process(double delta)
        {
            long from = System.Diagnostics.Stopwatch.GetTimestamp();
            Town.PoseFrame();
            Town.LastPoseMs = (float)System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds;
        }
    }

    bool Night()
    {
        float t = (float)_places.Zone.TimeOfDay;
        return t < 0.24f || t > 0.8f;
    }

    /// <summary>
    /// A body (some 30 ms of mesh) or a weapon's model in hand (15 ms) is made at most once a frame across every town, and only
    /// while the frame's loading allowance lasts: three bodies a tick, as a town came into view, held frames for 150 ms.
    /// </summary>
    static ulong _builtIn;

    /// <summary>The next of what draws them, if this frame has room for it: their body, then the weapon in their hand.</summary>
    void BuildNext(Person p)
    {
        ulong frame = Engine.GetProcessFrames();
        if (frame == _builtIn || PlanetSurface.Fx.LoadBudget.Left() <= 0 || _preparing is { IsCompleted: false }) return;
        _builtIn = frame;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        if (p.View == null) MakeBody(p);
        else HoldWeapon(p);
        PlanetSurface.Fx.LoadBudget.Spend(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }
    /// <summary>Close enough that someone sees you and answers with their body (greets, waves you off, startles), m.</summary>
    const float ActRange = 48f;
    /// <summary>Physics ticks so far, and how many this town step covers (a far town steps every few ticks with the time between).</summary>
    int _tick, _step = 1;
    float _owed;
    /// <summary>What the town stepped and drew round at its last step, in the place's frame: the world's focus (one point until T2.4 gives each interest point its own).</summary>
    Vector3 _here;

    /// <summary>The sleepers on the town's world at its last step: each as its creatures see them, and their feet in the place's frame.</summary>
    readonly List<(SleeperTarget Who, Vector3 Feet)> _sleepers = new();

    void SeeSleepers()
    {
        _sleepers.Clear();
        WildlifePatch patch = _places.Zone.Wildlife;
        for (int si = 0; si < patch.Sleepers.Count; si++) // by index: no enumerator boxed every tick
            if (patch.Sleepers[si] is SleeperTarget s && s.Sleeper.Body.Zone == _places.Zone) _sleepers.Add((s, Local(s.Sleeper.Body.WorldFeet)));
    }

    /// <summary>
    /// The one way the town picks a sleeper to deal with: the one nearest a point in the place's frame (only one who can still be
    /// fought, not down, when <paramref name="fought"/>), and their feet there; null when there is none. Each person's "you" is the
    /// sleeper nearest them; the town's mood stays one, toward the Sleepers.
    /// </summary>
    SleeperTarget Nearest(Vector3 at, bool fought, out Vector3 feet)
    {
        SleeperTarget best = null;
        float near = float.MaxValue;
        feet = at;
        foreach (var (who, f) in _sleepers)
        {
            float d = (f - at).LengthSquared();
            if (d >= near || fought && Brain.Down(who)) continue;
            (best, near, feet) = (who, d, f);
        }
        return best;
    }

    /// <summary>The sleeper a person would fight now: the nearest to them who can be fought (tests).</summary>
    public Sleeper FoeOf(Person p) => Nearest(p.Pos, fought: true, out _)?.Sleeper;

    /// <summary>Far towns step less often, as their people already pose less often (<see cref="PersonView.PoseEvery"/>): measurements switch it off.</summary>
    public static bool Spaced = true;

    /// <summary>The place down (only those out on the land about), how many ticks its people's moods are settled over, a share each tick.</summary>
    const int DownEvery = 6;

    /// <summary>Whether a person this far off is due a step this town step: every <see cref="PersonView.PoseEvery"/> ticks, whichever tick of the step's span that falls on.</summary>
    bool Due(int who, float away) => (_tick + who) % PersonView.PoseEvery(away) < _step;

    /// <summary>How far a point (the place's frame) is from the place's nearest cell, flat, m.</summary>
    float Away(Vector3 local)
    {
        BlockGrid g = Memory.Inst.Blocks;
        float dx = MathF.Max(0f, MathF.Max(g.Min.X - local.X, local.X - (g.Min.X + g.Size.X)));
        float dz = MathF.Max(0f, MathF.Max(g.Min.Z - local.Z, local.Z - (g.Min.Z + g.Size.Z)));
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>The last tick's walking of everyone out on a run, ms by <see cref="SkyTraffic.Clock"/> (measurements: the far ones are a point stepped along a way).</summary>
    public float LastRunsMs { get; private set; }
    /// <summary>What the last tick over a millisecond of it went on (measurements).</summary>
    public string LastRunsNote { get; private set; } = "";
    long _built;

    void Tick(float tickDt)
    {
        if (_view == null) return;
        TakeRoll();
        if (!Rolled) return;
        bool standing = _place is { Ready: true, Dormant: false };
        bool runs = false;
        foreach (Person p in People) runs |= p.Run != null && !p.Gone;
        if (!standing && !runs) { if (_place == null) Close(); return; }
        _searchAside = true; // from here on the main thread asks: new routes come from a worker
        Vector3 here = _here = Local(_places.NearestPoint(Centre));
        SeeSleepers();
        _tick++;
        _looks = 0;
        _staleFor = _place is { Stale: > 0 } ? _staleFor + tickDt : 0f;
        if (_tick % 4 == 0) Sweep(here);
        bool night = Night();
        float time = (float)_places.Zone.TimeOfDay;
        // Out on a run, every tick in their own turn by how far off they are (the place's pace is the place's): the same
        // walk whether the place stands or not, a body near you, a point stepped along the way far off.
        if (runs)
        {
            double from = SkyTraffic.Clock();
            if (!standing)
            {
                _clock += tickDt;
                Sense(tickDt);
                MoodTick(tickDt, DownEvery);
                Held();
            }
            double kept = SkyTraffic.Clock();
            _built = 0;
            _step = 1;
            for (int who = 0; who < People.Count; who++)
                if (People[who].Run != null) Step(People[who], who, here, tickDt, night, time);
            double walked = SkyTraffic.Clock();
            if (!standing) KeepApart(tickDt, all: false); // (the place down: only they are about to keep apart)
            Miss();
            LastRunsMs = (float)(SkyTraffic.Clock() - from);
            if (LastRunsMs > 1f) LastRunsNote = $"the town's own {kept - from:F2}, their steps {walked - kept:F2}, kept apart {LastApartMs:F2} ms; bodies built {_built * 1000.0 / System.Diagnostics.Stopwatch.Frequency:F2} ms";
        }
        // A town whose nearest cell is far off steps as seldom as its nearest person would be posed, with the time it missed.
        _owed += tickDt;
        int every = Spaced ? PersonView.PoseEvery(Away(here)) : 1;
        if (!standing || _tick % every != 0)
        {
            if (runs) Solids(here, tickDt);
            return;
        }
        _step = every;
        tickDt = _owed;
        _owed = 0f;
        _clock += tickDt;
        Voices(here, tickDt);
        Worms(tickDt);
        Sense(tickDt);
        Word(tickDt);
        MoodTick(tickDt);
        Held();
        for (int who = 0; who < People.Count; who++)
            if (People[who].Run == null) Step(People[who], who, here, tickDt, night, time);
        KeepApart(tickDt);
        Solids(here, tickDt);
    }

    /// <summary>Whoever a Husk has by the head (out in the open, or in a place's rooms) stays where they are taken.</summary>
    void Held()
    {
        _held.Clear();
        WildlifePatch patch = _places.Zone.Wildlife;
        for (int si = 0; si < patch.SimCount; si++)
            if (patch.SimAt(si, out _) is { } wild)
                foreach (Creature c in wild.Creatures)
                    if (c.Phase == AttackPhase.Hold && Of(c.Holding) is { } h && h.Town == this) _held.Add(h);
    }

    /// <summary>
    /// One of them, a step of their day (or of their run) with the time since their last: kept and drawn by how far they are from
    /// <paramref name="here"/>, and dealing with the sleeper nearest them (<see cref="Nearest"/>).
    /// </summary>
    void Step(Person p, int who, Vector3 here, float tickDt, bool night, float time)
    {
        if (p.Gone) return;
        p.StunReady = MathF.Max(0f, p.StunReady - tickDt);
        p.StunFor = MathF.Max(0f, p.StunFor - tickDt);
        // Whoever a Husk holds, or a stun has caught, stays where they are.
        if ((p.StunFor > 0f || _held.Contains(p)) && !p.Dead)
        {
            p.Now = 0f;
            Pose(p, who, (here - p.Pos).Length(), tickDt);
            return;
        }
        if (p.Dead)
        {
            // Going down, then lying where they fell; the hurt flash fades whatever happens. (The sim's, drawn or not: the rest
            // is their drawn body's, a ragdoll laid once it comes to rest.)
            p.Hurt = MathF.Max(0f, p.Hurt - tickDt);
            p.Down = MathF.Min(1f, p.Down + tickDt * 1.8f);
            Ease(p, tickDt);
            if (p.View == null) { BuildNext(p); if (p.View == null) return; }
            float lying = (here - p.Pos).Length();
            if (p.Laid)
            {
                // Down: only seen or not as you come and go, and posed where they lie when they come into view.
                p.Saved += tickDt;
                if (!Due(who, lying)) return;
                bool was = p.View.Visible;
                if (Shown(p, lying, p.Saved) && !was) PoseBody(p, who, p.Saved);
                p.Saved = 0f;
                return;
            }
            // Laid once the limp body has come to rest (it falls as a ragdoll, onto whatever is under it).
            p.Laid = p.Down >= 1f && p.Rig.Settled && p.Hurt <= 0f;
            Owe(p, who, lying, tickDt);
            return;
        }
        if (p.View == null || p.Holder == null && p.Model == null && Wields(p)) { long b = System.Diagnostics.Stopwatch.GetTimestamp(); BuildNext(p); _built += System.Diagnostics.Stopwatch.GetTimestamp() - b; }
        // Far from you a town needn't move every tick: each in their turn, with the time they missed,
        // the further off the fewer times a second (and so their bodies are posed).
        p.Saved += tickDt;
        float away = (here - p.Pos).Length();
        p.Far = away > FarSchedule;
        // Nothing under them: falling, whatever they were at, every step till down (Town.Falls).
        if ((p.Airborne || p.CheckFor > 0f) && Falling(p, p.Saved) || p.ClimbTo != null && Climb(p, p.Saved) || (p.Swimming || p.Wading) && Water(p, p.Saved))
        {
            Pose(p, who, away, p.Saved);
            p.Saved = 0f;
            return;
        }
        if (!Due(who, away)) return;
        float dt = p.Saved;
        p.Saved = 0f;
        InBed(p, dt);
        // Whom they deal with: the sleeper nearest them (where they are looking is what they point at); the one they'd fight, the nearest still standing.
        SleeperTarget near = Nearest(p.Pos, fought: false, out Vector3 player);
        SleeperTarget foe = Nearest(p.Pos, fought: true, out Vector3 foeAt);
        float close = (player - p.Pos).Length();
        if (near != null && close < ActRange && p.Looks != null && !p.Asleep)
        {
            Vector3 look = near.Forward.LengthSquared() > 1e-4f ? near.Forward.Normalized() : Vector3.Forward;
            Acts(p, player, player + Vector3.Up * 1.6f, look, close, dt);
        }
        bool guard = p.Role == "guard";
        p.Hurt = MathF.Max(0f, p.Hurt - dt);
        // Until it reaches them, they carry on as they were; then a start, and they act. (Out on a run, what they make of you is theirs.)
        Mood mood = p.Run is { Wronged: true } ? Mood.Hostile : Memory.Mood;
        if (!p.Reacted)
        {
            if (_clock < p.ReactAt) mood = _moodBefore;
            else { p.Reacted = true; p.Path = null; p.Step = 0; p.Partner = null; p.StartleFor = 0.7f; }
        }
        // Their day over (each job keeps its own hours), or the place turned hostile: home, or to cover.
        // The guards and the law keep their posts round the clock, and turn on you.
        bool offDuty = !guard && p.Looks != null ? !p.Figure.OutAt(time) : night;
        p.ScaredFor = MathF.Max(0f, p.ScaredFor - dt);
        p.ShovedFor = MathF.Max(0f, p.ShovedFor - dt);
        p.ShooFor = MathF.Max(0f, p.ShooFor - dt);
        p.AvoidFor = MathF.Max(0f, p.AvoidFor - dt);
        // Something dangerous about: those who answer it with a gun fight it, as a hostile place's fighters fight you (Town.Combat);
        // the rest go to their doors (the scared at a run, those keeping wide of it at a walk); a barricaded place keeps everyone in.
        if (Combat(p, foe?.Sleeper, foeAt, mood, dt))
        {
            Pose(p, who, away, dt);
            return;
        }
        if (p.Run != null)
        {
            // Out on the land: on with the run, or home along it (Town.Runs).
            Trek(p, here, mood, offDuty, dt);
            Pose(p, who, away, dt);
            return;
        }
        bool scared = p.ScaredFor > 0f || Barricaded;
        bool fighter = mood == Mood.Hostile && Fighter(p) && p.ScaredFor <= 0f;
        bool hide = !guard && (offDuty || mood == Mood.Hostile && !fighter || scared || p.AvoidFor > 0f);
        if (hide && !p.Asleep)
        {
            // Home, wherever they were going, to their bed or a seat by their spot (NightSpot). From a fright they run for
            // the nearest that isn't toward what frightened them (what they saw, else you) and cower there, in sight.
            p.Fleeing = mood == Mood.Hostile || scared;
            if (p.Refuge < 0) p.Refuge = p.Fleeing ? Refuge(p, _clock - p.FleeAt < 2f ? p.FleeFrom : player) : NightSpot(p);
            if (p.Spot != p.Refuge || p.Path == null) GoTo(p, p.Refuge);
            // No way there from here (the floor gone between, say): another of the homes.
            if (p.Asked < 0 && p.Path is { Count: 0 } && (p.Pos - At(p.Refuge)).Length() > 1.5f && _homes.Length > 1) p.Refuge = _homes[_rng.Below(_homes.Length)];
            p.Speed = p.Fleeing ? 3.4f : MathF.Max(p.Speed, 1.5f); // home before dark: a brisk walk
            Arrive(p, dt, offDuty && !p.Fleeing);
            Pose(p, who, away, dt);
            return;
        }
        // Morning, or the fright over, or a fright in the night: up and about.
        if (!hide) p.Refuge = -1;
        if (!hide || p.Asleep && (mood == Mood.Hostile || scared)) Wake(p);
        if (p.Asleep) { Pose(p, who, away, dt); return; }
        if (guard && mood != Mood.Hostile && foe != null && Pursuit(p, foeAt, dt))
        {
            Pose(p, who, away, dt);
            return;
        }
        if (guard && mood != Mood.Hostile && foe != null && Checkpoint(p, foeAt, mood, dt))
        {
            Pose(p, who, away, dt);
            return;
        }
        // Unwelcome, you: off their post, they make for it before anything else (watching you on the way).
        if (guard && mood != Mood.Hostile && Unwelcome && (p.Pos - At(p.Spawn.Spot)).Length() > 2f)
        {
            if (p.Spot != p.Spawn.Spot || p.Path == null || p.Step >= p.Path.Count) GoTo(p, p.Spawn.Spot);
            Move(p, dt);
            Pose(p, who, away, dt);
            return;
        }
        if (guard && mood != Mood.Peaceful && foe != null && (foeAt - p.Pos).Length() < 40f)
        {
            Guard(p, foeAt, mood, dt);
            Pose(p, who, away, dt);
            return;
        }
        if (Move(p, dt))
        {
            p.Wait -= dt;
            if (p.Wait <= 0f) Next(p);
            else Idle(p, dt);
        }
        Pose(p, who, away, dt);
    }

    /// <summary>Walks a person along their path; true once they are there (or have no path).</summary>
    bool Move(Person p, float dt)
    {
        if (p.Yield > 0f && p.Path != null && p.Step < p.Path.Count)
        {
            // Letting someone through first: a step back out of their way.
            p.Yield -= dt;
            Vector3 back = new(MathF.Sin(p.Yaw), 0f, MathF.Cos(p.Yaw));
            Vector3 stepped = Unpressed(p, p.Pos, p.Pos + back * 0.5f * dt);
            if (OnGrid(stepped)) p.Pos = stepped;
            p.Now = Mathf.MoveToward(p.Now, 0f, PeopleAccel * 2f * dt);
            return false;
        }
        if (p.Path == null || p.Step >= p.Path.Count)
        {
            // Their way there being worked out (on a worker): once it is in, off they go.
            if (p.Asked >= 0)
            {
                int asked = p.Asked;
                p.Asked = -1;
                GoTo(p, asked);
                if (p.Path is { Count: > 0 }) return false;
            }
            p.Now = 0f;
            // Standing about: still off the furniture (a tall one under a hanging lamp steps out from under it).
            OffParts(p, p.Pos, dt);
            return true;
        }
        // The doors ahead opened as they come (a door they may not open: they wait where they are).
        if (!ThroughDoors(p)) { p.Now = 0f; return true; }
        // Pushed or stepped on past a point of their way (in a crowd; a new way from the middle of the cell they stand in): on to
        // the next where a body gets there straight, never turned back for it. (Not out of a seat, nor the last of the way: walked as they lie.)
        while (p.Step < p.Path.Count - 2 && p.Seat < 0 && Passed(p.Pos, p.Path[p.Step], p.Path[p.Step + 1]) && Shortcut(p.Pos, p.Path[p.Step + 1])) p.Step++;
        // A point of it the furniture leaves no room to stand on, a hand's breadth off: passed too (never pressed into the furniture for it).
        while (p.Step < p.Path.Count - 1 && p.Seat < 0 && !(ToSeat(p) && p.Step >= p.Path.Count - 2) && _parts != null && Flat(p.Path[p.Step] - p.Pos) < 0.3f
               && _parts.Gap(p.Path[p.Step], BodyRadius(p), Height(p)) < 0f) p.Step++;
        Vector3 to = p.Path[p.Step];
        Vector3 d = to - p.Pos;
        float flat = new Vector2(d.X, d.Z).Length();
        // Eases into a walk and out of it, slowing only for the last of the way; corners keep their pace.
        bool last = p.Step >= p.Path.Count - 1;
        // Coming up on a crowd at the end of their way (not into a seat or a bed: walked as it lies): they stop at its edge, an arm's length off the nearest, not pressed into it.
        if (last && !ToSeat(p) && InTheWay(p) is { } ahead && (ahead.Pos - p.Pos).Length() < BodyRadius(p) + BodyRadius(ahead) + PersonalSpace.ArmsLength * 2f && Settles(p)) return true;
        float pace = p.Speed * p.Feel.Pace; // their mood sets their pace
        float wanted = last ? MathF.Min(pace, MathF.Max(0.3f, MathF.Sqrt(2f * PeopleAccel * flat))) : pace;
        // Behind someone going their way: on at their pace an arm's length back, never into them (Town.Space).
        wanted = Following(p, wanted, pace);
        p.Now = Mathf.MoveToward(p.Now, wanted, PeopleAccel * dt);
        float step = p.Now * dt;
        // Turns a corner a stride early, not on the spot.
        // (Not out of a seat or into one: that way is walked as it lies, clear of the furniture round it.)
        bool exact = p.Step == 0 && p.Seat >= 0 || p.Step >= p.Path.Count - 2 && p.Spot >= 0 && p.Spot < _own.Count && _own[p.Spot] != null;
        // (Among furniture the corner is turned at the point itself: the gap it goes through is no wider.)
        float cut = last || exact ? 0.05f : _fixed != null && _fixed.Touches(to, PlaceParts.PersonRadius, PlaceParts.PersonHeight) ? 0.1f : 0.4f;
        if (flat < step || flat < cut)
        {
            if (last)
            {
                Vector3 from = p.Pos;
                p.Pos = to;
                if (p.Spot >= 0 && p.Spot < _own.Count && _own[p.Spot] != null) { p.Seat = p.Spot; p.GettingUp = true; }
                else OffParts(p, from, dt); // (at a bench or a counter, never in it)
            }
            p.Step++;
            return p.Step >= p.Path.Count;
        }
        Vector3 was = p.Pos;
        if (p.Sitting) p.GettingUp = true;
        // Never further into anyone: round them (Town.Space); held by one, at the pace they really go (no walking on the spot).
        Vector3 meant = p.Pos + new Vector3(d.X, 0f, d.Z) / flat * step;
        p.Pos = Unpressed(p, was, meant);
        bool byBody = (p.Pos - meant).LengthSquared() > 1e-8f;
        if (byBody && dt > 0f) p.Now = MathF.Min(p.Now, Flat(p.Pos - was) / dt);
        if (p.Seat >= 0 && !InSeat(p, p.Seat)) p.Seat = -1; // up and out of it
        p.Pos.Y = Mathf.Lerp(p.Pos.Y, to.Y, MathF.Min(1f, step / MathF.Max(flat, 0.01f)));
        // Feet on what is under them: the floor, or the stair's slope, never sunk into it or above it.
        if (Ground(p.Pos) is float ground && MathF.Abs(ground - p.Pos.Y) < 0.75f) p.Pos.Y = ground;
        else if (_clock - p.NoFloorAt > 1f && !Floored(p.Pos)) (p.CheckFor, p.NoFloorAt) = (MathF.Max(p.CheckFor, 0.05f), _clock); // (no floor under them by the blocks: looked under, Town.Falls)
        // And never into the furniture or the clutter: held off its real shape.
        OffParts(p, was, dt);
        // Held where it stood (a piece across the straight way to the next point): round it, by a way found over the cells there.
        if (!byBody && (p.Pos - was).LengthSquared() < 1e-8f && _parts != null && (p.Blocked += dt) > 0.5f)
        {
            p.Blocked = 0f;
            if (_parts.WayRound(p.Pos, to, BodyRadius(p), Height(p), Place.WallsOf(_nav), PlaceParts.PersonRadius) is { Count: > 0 } round) p.Path.InsertRange(p.Step, round);
        }
        Headway(p, dt);
        Turn(p, d, dt);
        p.Sitting = false;
        return false;
    }

    const float PeopleAccel = 3f;

    /// <summary>Bound for a seat or a bed (a spot with furniture of its own), whose last steps are walked as they lie.</summary>
    bool ToSeat(Person p) => p.Spot >= 0 && (p.Spot < _own.Count && _own[p.Spot] != null || p.Spot < _lie.Count && _lie[p.Spot] != null);

    /// <summary>A point of a way is behind someone already: within a metre of it and on past it toward the next.</summary>
    static bool Passed(Vector3 at, Vector3 point, Vector3 next) => Flat(at - point) < 1f && (at - point).Dot(next - point) > 0f;

    /// <summary>How fast someone turns at most, rad/s; how much faster the nearer they are off the way they want; how quickly a turn gets going, and settles, rad/s².</summary>
    const float TurnRate = 4.5f, TurnGain = 6f, TurnUp = 14f, TurnDown = 30f;

    /// <summary>
    /// Turns someone toward a way (flat) at a natural rate: eased into the turn and out of it, never snapped round, so a way that
    /// changes by a little now and then is a sway, not a flick (a point less than a step off is no way to turn to).
    /// </summary>
    static void Turn(Person p, Vector3 way, float dt)
    {
        if (Flat(way) < 0.25f) return;
        float off = Mathf.AngleDifference(p.Yaw, MathF.Atan2(-way.X, -way.Z));
        float want = Math.Clamp(off * TurnGain, -TurnRate, TurnRate);
        p.Spin = Mathf.MoveToward(p.Spin, want, (want * p.Spin >= 0f && MathF.Abs(want) > MathF.Abs(p.Spin) ? TurnUp : TurnDown) * dt);
        float by = p.Spin * dt;
        if (by * off >= 0f && MathF.Abs(by) >= MathF.Abs(off)) (by, p.Spin) = (off, 0f);
        p.Yaw += by;
    }

    void GoTo(Person p, int spot)
    {
        (p.StuckFor, p.Held, p.Spin) = (0f, false, 0f);
        p.ProgressAt = p.Pos;
        if (spot == p.Spot && p.Path != null && p.Step >= p.Path.Count && (p.Pos - At(spot)).Length() < 1.5f) return;
        if (spot == p.Spot && p.Path != null && p.Step >= p.Path.Count)
        {
            // Moved off it (pushed, or after something): back to it by the walking grid.
            p.Path = PathFromHere(p, spot, out bool coming) ?? new List<Vector3>();
            p.Step = 0;
            if (coming) p.Asked = spot;
            return;
        }
        List<Vector3> path = PathFrom(p, spot, out bool pending);
        if (pending)
        {
            // The way there is being worked out: they stand a moment where they are, and go once it comes (Move).
            p.Path = new List<Vector3>();
            p.Step = 0;
            p.Asked = spot;
            return;
        }
        p.Asked = -1;
        // Called away on the last step into a seat (in its cells, not yet sat): out of it as from a seat, the way they came in.
        if (p.Seat < 0 && InSeat(p, p.Spot)) p.Seat = p.Spot;
        if (path == null)
        {
            // Landed somewhere their routes don't know (a fall): on by a way from where they stand, out by climbing, or home over the
            // land off the place's grid (Town.Falls).
            if (p.Falls > 0 && OnAfterFall(p)) return;
            // No way there from here: they stay where they are a while rather than walk through anything.
            p.Path = new List<Vector3>();
            p.Step = 0;
            p.Wait = MathF.Max(p.Wait, 4f);
            return;
        }
        p.Left = p.Spot;
        p.Spot = spot;
        // (Off a bench or a counter they stood pressed up to at their work, as out of a seat: clear of it as they go.)
        if (_parts != null && _parts.Gap(p.Pos, BodyRadius(p), Height(p)) < 0f) p.GettingUp = true;
        p.Step = 0;
        if (p.Far && !p.Fleeing && (path[^1] - _here).Length() > FarSchedule && !Taken(p, path[^1]))
        {
            // Far from you there and back: there already, their day kept as a schedule. (Running from a fright, or coming
            // nearer you, they go on foot: nobody frightened turns up somewhere new; nor does anyone where another already stands.)
            p.Pos = path[^1];
            p.Path = new List<Vector3>();
            return;
        }
        p.Path = path;
    }

    List<Vector3> PathFrom(Person p, int spot, out bool pending)
    {
        // From the spot they are at (or near) along the worked-out route; called away partway, from where they are.
        if ((p.Pos - At(p.Spot)).Length() > 1.2f && !InSeat(p, p.Spot)) return PathFromHere(p, spot, out pending);
        return PathBetween(p.Spot, spot, out pending);
    }

    /// <summary>A spot of one of these tags, near this one where there is one (null if the place has none).</summary>
    int? Haunt(Person p, string[] tags)
    {
        if (tags == null || tags.Length == 0) return null;
        // In a room their job is done in, most of the time (Town.Placement).
        if (Fitting(p, tags) is int fit) return fit;
        var near = Spots.Select((s, i) => (s, i)).Where(t => Array.IndexOf(tags, t.s.Tag) >= 0).OrderBy(t => t.s.Cell.Manhattan(Spots[p.Spot].Cell) + _rng.Below(12)).Take(3).ToList();
        return near.Count == 0 ? null : near[_rng.Below(near.Count)].i;
    }

    /// <summary>
    /// What a person does next, by their job's day (data: <see cref="RoleLook"/>): a trader or a
    /// worker keeps their place; guards walk a short beat; the law patrols the streets and comes
    /// back to its checkpoint; farmers and mechanics go from task to task and bend to each; a medic
    /// goes round people; elders sit; children play; a drunk roams from bench to bench; a
    /// scavenger leaves by the way in and comes back later. Spawn roles from the place's data
    /// still lead where the job says nothing.
    /// </summary>
    void Next(Person p)
    {
        p.Partner = null;
        p.Working = false;
        // Of an evening, off duty: to the fire or the common room (Town.Placement).
        if (Gather(p)) return;
        var linked = Data.Links.Where(l => l.A == p.Spot || l.B == p.Spot).Select(l => l.A == p.Spot ? l.B : l.A).ToList();
        RoleLook day = p.Looks?.Figure.Routine;
        string moves = day?.Moves ?? "wander";
        // Unwelcome, you: every guard and the law keep their post at the way in.
        if (p.Role == "guard" && Unwelcome) { GoTo(p, p.Spawn.Spot); p.Wait = 4f; return; }
        switch (moves)
        {
            case "patrol":
            {
                // From the checkpoint to a far spot and back: the streets walked, the way in kept.
                int post = p.Spawn.Spot;
                var routes = Data.Routes.Select(r => r.A == p.Spot ? r.B : r.B == p.Spot ? r.A : -1).Where(i => i >= 0).ToList();
                int far = routes.Count > 0 ? routes[_rng.Below(routes.Count)] : linked.Count > 0 ? linked[_rng.Below(linked.Count)] : post;
                GoTo(p, p.Spot != post ? post : far);
                p.Wait = p.Spot == post ? 10f + _rng.Float() * 10f : 3f + _rng.Float() * 3f;
                return;
            }
            case "work":
                if (Haunt(p, day.Haunts) is int task)
                {
                    GoTo(p, task);
                    p.Working = true;
                    p.Wait = 12f + _rng.Float() * 16f;
                    return;
                }
                break;
            case "visit":
            {
                // To someone out and about, to look them over; between rounds, their own place.
                Person who = People.Where(o => o != p && !o.Dead && !o.Asleep && o.Job != PersonRole.Guard && o.Job != PersonRole.Lawman).OrderBy(_ => _rng.Next()).FirstOrDefault();
                if (who != null && _rng.Float() < 0.6)
                {
                    GoTo(p, who.Spot);
                    p.Partner = who;
                    p.Working = true;
                    p.Wait = 6f + _rng.Float() * 6f;
                    return;
                }
                if (Haunt(p, day.Haunts) is int base_) GoTo(p, base_);
                p.Wait = 5f + _rng.Float() * 6f;
                return;
            }
            case "sit":
            case "roam":
                if (Haunt(p, day.Haunts) is int seat)
                {
                    GoTo(p, seat);
                    p.Wait = moves == "sit" ? 20f + _rng.Float() * 25f : 6f + _rng.Float() * 14f;
                    return;
                }
                break;
            case "leave":
                // Out by the way in to somewhere worth picking over and back with what they found, on foot all the way (Town.Runs).
                int gate = Gate;
                if (p.Spot == gate && (_planFor == p || _rng.Float() < 0.7) && SetOut(p))
                {
                    p.Wait = 1f;
                    return;
                }
                if (p.Spot != gate && _rng.Float() < 0.5)
                {
                    GoTo(p, gate);
                    p.Wait = 1f + _rng.Float() * 2f;
                    return;
                }
                break;
        }
        switch (p.Role)
        {
            case "vendor":
            case "worker":
                // They stay at their stall or their work; now and then a step and back.
                p.Working = p.Role == "worker";
                p.Wait = 8f + _rng.Float() * 10f;
                // Now and then to a bench or a counter in the rooms round them, and back.
                if (_rng.Float() < 0.4 && Haunt(p, p.Role == "vendor" ? Keep : Bench) is int at && at != p.Spot) { GoTo(p, at); p.Working = true; }
                return;
            case "guard":
                // A short beat: to a spot nearby and back to the post; unwelcome, you, they keep the post.
                int post = p.Spawn.Spot;
                if (Unwelcome) { GoTo(p, post); p.Wait = 4f; return; }
                GoTo(p, p.Spot != post ? post : linked.Count > 0 ? linked[_rng.Below(linked.Count)] : post);
                p.Wait = 6f + _rng.Float() * 8f;
                return;
            case "rusher":
                var routes = Data.Routes.Where(r => r.A == p.Spot || r.B == p.Spot).ToList();
                int far = routes.Count > 0 ? (routes[_rng.Below(routes.Count)] is var r && r.A == p.Spot ? r.B : r.A)
                    : linked.Count > 0 ? linked[_rng.Below(linked.Count)] : p.Spot;
                GoTo(p, far);
                p.Wait = 2f + _rng.Float() * 4f;
                return;
            default:
                if (p.Figure?.Playful == true)
                {
                    // Children run about: after another child, round a grown-up, off somewhere and back, in quick bursts with sudden stops.
                    Person other = People.Where(o => o != p && !o.Dead && !o.Asleep && o.Pos.DistanceSquaredTo(p.Pos) < 400f).OrderBy(_ => _rng.Next()).FirstOrDefault();
                    int dash = other != null && _rng.Float() < 0.6 ? other.Spot : linked.Count > 0 ? linked[_rng.Below(linked.Count)] : p.Spot;
                    GoTo(p, dash);
                    p.Speed = 2.4f + _rng.Float() * 1.4f;
                    p.Wait = 0.3f + _rng.Float() * 1.6f;
                    return;
                }
                // A child goes where a grown-up is.
                Person minder = p.Figure?.Stage == LifeStage.Child ? People.Where(o => o != p && !o.Dead && !o.Asleep && o.Figure?.Stage != LifeStage.Child).OrderBy(o => o.Pos.DistanceSquaredTo(p.Pos)).FirstOrDefault() : null;
                if (minder != null) GoTo(p, minder.Spot);
                else if (_rng.Float() < 0.35 && Haunt(p, Seat) is int seat_) GoTo(p, seat_); // a sit down in one of the rooms
                else if (linked.Count > 0) GoTo(p, linked[_rng.Below(linked.Count)]);
                p.Wait = 4f + _rng.Float() * 9f;
                // Someone else already at this spot: they stop and chat.
                p.Partner = People.FirstOrDefault(o => o != p && !o.Dead && !o.Asleep && o.Spot == p.Spot && o.Partner == null && o.Role is "wanderer" or "rusher");
                if (p.Partner != null) { p.Partner.Partner = p; p.Partner.Wait = p.Wait; }
                return;
        }
    }

    /// <summary>At a spot: sit at a sit spot, face a partner to chat, bend to work.</summary>
    void Idle(Person p, float dt)
    {
        string tag = Spots[p.Spot].Tag;
        FaceSpot(p, dt);
        string moves = p.Looks?.Figure.Routine?.Moves ?? "wander";
        p.Sitting = tag == "sit" && moves is "wander" or "sit" or "roam" && p.Role is not ("guard" or "vendor");
        if (p.Partner != null && !p.Partner.Dead)
        {
            Vector3 d = p.Partner.Pos - p.Pos;
            if (d.LengthSquared() > 0.01f) p.Yaw = Mathf.LerpAngle(p.Yaw, MathF.Atan2(-d.X, -d.Z), MathF.Min(1f, dt * 4f));
        }
    }

    /// <summary>A guard in a wary or hostile place: watches you. (Hostile, they fight with what they carry: Town.Combat.)</summary>
    void Guard(Person p, Vector3 player, Mood mood, float dt)
    {
        Vector3 d = player - p.Pos;
        p.Yaw = Mathf.LerpAngle(p.Yaw, MathF.Atan2(-d.X, -d.Z), MathF.Min(1f, dt * 6f));
    }

    /// <summary>The place's standing with the Sleepers, held by their record (<see cref="FactionRecord"/>); below this they treat you as a wary place would.</summary>
    public float Standing => _faction.StandingWith(Memory.Site.Id);
    public const float StandingWary = Temper.StandingWary;

    /// <summary>Checkpoint warnings and gun holds, outside a hostile place (tests).</summary>
    public int Halts { get; private set; }
    public int HoldAims { get; private set; }

    /// <summary>Whether you count as unwelcome here: a wary place, or one whose standing with you has fallen.</summary>
    public bool Unwelcome => Memory.Mood == Mood.Wary || Standing < StandingWary;

    /// <summary>
    /// A guard at their post, or the law at its checkpoint by the way in, when you are unwelcome:
    /// you come up, they face you and warn you off (the stop); come on closer while warned and the
    /// gun comes up on you; back off and it goes down. Nobody fires outside a hostile place.
    /// True while they're dealing with you.
    /// </summary>
    bool Checkpoint(Person p, Vector3 player, Mood mood, float dt)
    {
        float away = (player - p.Pos).Length();
        bool post = (p.Pos - Walk(Spots[p.Spawn.Spot].Cell)).Length() < 4f;
        if (!post || !Unwelcome || away > 12f || p.Looks == null)
        {
            if (p.Halt > 0f || p.Holding) { p.Halt = 0f; p.Holding = false; }
            return false;
        }
        Vector3 d = player - p.Pos;
        p.Yaw = Mathf.LerpAngle(p.Yaw, MathF.Atan2(-d.X, -d.Z), MathF.Min(1f, dt * 5f));
        p.Now = 0f;
        if (p.Halt <= 0f) Halts++;
        p.Halt += dt;
        if (!p.Holding && away < 5f && p.Halt > 1.6f && Weapons.Ranged(p.Figure.Prop)) { p.Holding = true; HoldAims++; }
        if (p.Holding && away > 7.5f) p.Holding = false;
        return true;
    }

    /// <summary>One of them takes aim at you (where from): their shot follows (<see cref="ShotFired"/>).</summary>
    public event Action<Vector3> Aimed;

    // ---- Being shot at, and shooting ------------------------------------------------------------------

    /// <summary>A sleeper fired in or at the town, from where they stood (world): a peaceful or wary place turns hostile, its people flee.</summary>
    public void Provoked(Vector3 by)
    {
        Gunshot(by);
        Vector3 at = Local(by);
        // Already hostile: a shot in or at the place tells them where its shooter is.
        if (Memory.Mood == Mood.Hostile) { if (_place != null) Alert(at); return; }
        _moodBefore = Memory.Mood;
        Memory.Mood = Mood.Hostile;
        // Each takes it in in their own time: the bold and the near first, children and the old later.
        var roll = Rng.For(Memory.Inst.SpawnSeed, "provoked", (long)(_clock * 100f));
        foreach (Person p in People)
        {
            if (p.Run != null) continue; // (out on a run, nobody tells them: they find out coming home)
            Figure f = p.Looks?.Figure;
            p.ReactAt = _clock + Reaction.Delay(p.Nerve, (p.Pos - at).Length(), saw: false, f?.Stage == LifeStage.Child, f?.Stage == LifeStage.Elder, roll);
            p.Reacted = false;
        }
        TurnedHostile?.Invoke();
    }

    public event Action TurnedHostile;
    Mood _moodBefore = Mood.Peaceful;
    Temper _temper;
    /// <summary>The way the first to react went: the rest mostly follow it.</summary>
    Stance? _setTone;

    /// <summary>Whether a world point is in the town's area.</summary>
    public bool Covers(Vector3 world) => Beyond(world) < 0f;

    /// <summary>How far a world point is outside the town's area, m (below 0 inside; far off when the town isn't standing).</summary>
    public float Beyond(Vector3 world)
    {
        if (_place == null) return float.MaxValue;
        Vector3 l = Local(world);
        return new Vector2(l.X - Data.AreaCenter.X, l.Z - Data.AreaCenter.Z).Length() - Data.AreaRadius;
    }

    /// <summary>The person nearest along a ray (world), within reach: the living, or with <paramref name="dead"/> the bodies lying about.</summary>
    public Person Along(Vector3 eye, Vector3 dir, float reach, out float distance, bool living = true, bool dead = true)
    {
        distance = reach;
        Person best = null;
        if (_place == null) return null;
        Vector3 e = Local(eye);
        foreach (Person p in People)
        {
            if (p.Gone || (p.Dead ? !dead : !living)) continue;
            float h = p.Looks?.Figure.Height ?? 1.75f;
            // A body is a ball round its middle as it lies.
            Vector3 c = p.Dead ? p.Pos + Vector3.Up * 0.25f : p.Pos + Vector3.Up * h * (p.Sitting ? 0.34f : 0.53f);
            float along = (c - e).Dot(dir);
            if (along < 0f || along > distance) continue;
            Vector3 off = e + dir * along - c;
            if (p.Dead ? off.Length() > 0.7f : new Vector2(off.X, off.Z).Length() > 0.35f || MathF.Abs(off.Y) > h * 0.53f) continue;
            distance = along;
            best = p;
        }
        return best;
    }

    void Fall(Person p)
    {
        _life?.Sim.Targets.Remove(p);
        if (p.Dropped) return;
        p.Dropped = true;
        Fell?.Invoke(p);
    }

    // ---- Bodies ---------------------------------------------------------------------------------------

    /// <summary>
    /// Who each of them is, from the bestiary: this world's people, in this world's clothes, with
    /// the look of their job. A hostile place's people have gone to raiding; what the world does to
    /// bodies shows on some of them, more on some than others.
    /// </summary>
    Action RollPeople(WorldLife life)
    {
        bool raiders = Memory.Mood == Mood.Hostile, farm = Memory.Inst.Family.Tags.Contains("farm");
        var roll = Rng.For(Memory.Inst.SpawnSeed, "townsfolk");
        // The place's founders: most here share a look; trade hubs and spaceports mix more.
        var tags = Memory.Inst.Family.Tags;
        Founders founders = life.People.FoundersOf(Memory.Inst.SpawnSeed, tags.Contains("spaceport") || tags.Contains("trade") || tags.Contains("market"), Memory.Inst.Family.Faction == Faction.Vharn);
        // Dressed for their own region of the world: its temperature and its humidity, off the world map, and its air at its height.
        SurfaceZone zone = _places.Zone;
        var map = zone.Planet.Map;
        founders.Locale = RegionAt(zone, Memory.Site.Entrance.X + 0.5, Memory.Site.Entrance.Z + 0.5);
        lock (life.People.Regions)
            if (life.People.Regions.Count == 0)
                for (int i = 0; i < 32; i++) life.People.Regions.Add(RegionAt(zone, (i * 0.618034 % 1.0) * map.WidthMeters, ((i * 0.381966 + 0.13) % 1.0) * map.HeightMeters));
        // How this group takes to outsiders: from its tech and its world, and then its own roll.
        Temper temper = Temper.Roll(_tech, Math.Clamp(life.World.Mutagen + life.World.Radiation * 0.15f, 0f, 1f), Memory.Inst.SpawnSeed);
        float hardened = life.People.HardenedChance(raiders, People.Count(q => q.Role != "wanderer"));
        int n = People.Count;
        var looks = new Species[n];
        var jobs = new PersonRole[n];
        var nerve = new float[n];
        for (int i = 0; i < n; i++)
        {
            PersonRole role = PeopleGenerator.RoleFor(People[i].Role, farm, roll);
            // Raiders keep a few who don't fight, and they don't dress for it.
            if (raiders && role != PersonRole.Child && role != PersonRole.Elder) role = PersonRole.Raider;
            bool raider = raiders; // everyone in a raider place is of it, children too, whatever they look like
            float twist = roll.Float();
            float mutation = life.World.Mutagen * twist * twist * 1.4f;
            // Now and then, where the world forces it, the one doing this job is a child.
            bool young = role is not (PersonRole.Child or PersonRole.Elder or PersonRole.Drunk) && roll.Chance(hardened);
            looks[i] = life.People.Person(Hash.Of(Memory.Inst.SpawnSeed, (ulong)i + 1), role, raider ? Occupancy.Raider : Occupancy.Friendly, mutation < 0.05f ? 0f : mutation, young: young, founders: founders);
            jobs[i] = role;
            nerve[i] = roll.Float();
        }
        // A place of copies: everyone in it is the same person.
        if (Data.Copies) for (int i = 1; i < n; i++) looks[i] = looks[0];
        var rigs = looks.Select(l => new HumanRig(l)).ToArray();
        // A few of them may not be what they seem: silent carriers, rolled as anyone is, nothing showing.
        HuskRules husks = life.Data.Husks;
        int carriers = Carriers.Roll(husks, life.Moving.Any(s => s.Husk), life.World.Coreward, n, roll);
        // (Only a body the worms can take: a machine never carries them.)
        var carrying = Enumerable.Range(0, n).Where(i => looks[i].Figure.Stage != LifeStage.Child && Husks.CanTurn(looks[i])).OrderBy(_ => roll.Float()).Take(carriers).ToHashSet();
        // Each to their place of work, a guard up on the lookout (Town.Placement).
        var index = Enumerable.Range(0, n).ToDictionary(i => People[i]);
        Posting posts = Stationing(p => jobs[index[p]]);
        // Worked out here; set on everyone on the roll's tick.
        return () =>
        {
            _temper = temper;
            for (int i = 0; i < n; i++)
            {
                Person p = People[i];
                (p.Looks, p.Rig, p.Job, p.Nerve, p.Carrier) = (looks[i], rigs[i], jobs[i], nerve[i], carrying.Contains(i));
                p.Speed *= jobs[i] switch { PersonRole.Elder => 0.78f, PersonRole.Drunk => 0.72f, _ => 1f };
                _carried.Add(new Carried());
            }
            CarriersAtStart = carrying.Count;
            Station(posts);
        };
    }

    /// <summary>The region at a world point: the map's temperature today (°C) and humidity there, and whether the world's air at the map's height there, that warm or cold, can be breathed unaided.</summary>
    public static Locale RegionAt(SurfaceZone zone, double x, double z)
    {
        Planets.Gen.WorldMap map = zone.Planet.Map;
        double wx = ((x % map.WidthMeters) + map.WidthMeters) % map.WidthMeters, wz = ((z % map.HeightMeters) + map.HeightMeters) % map.HeightMeters;
        int cx = (int)Math.Floor(wx / map.CellSize) % map.Width, cz = (int)Math.Floor(wz / map.CellSize) % map.Height;
        int k = Math.Clamp(cz, 0, map.Height - 1) * map.Width + Math.Clamp(cx, 0, map.Width - 1);
        float tempC = map.Temperature[k];
        var (oxygen, toxic) = zone.AirAt(new Vector3((float)x, map.Elevation[k], (float)z));
        var breath = zone.Data.Breathing;
        bool bad = !breath.Oxygen.Breathable(oxygen, toxic, breath.Temperature.HardToBreathe(tempC));
        return new Locale { TempC = tempC, Humidity = map.Humidity[k], BadAir = bad };
    }

    // ---- The worms among them ----------------------------------------------------------------------

    readonly List<Carried> _carried = new();
    readonly List<int> _rise = new();
    readonly HashSet<Person> _held = new();
    float _wormsIn;
    const float WormsEvery = 0.25f;

    /// <summary>Silent carriers rolled for the place, and those who have dropped the act since (tests).</summary>
    public int CarriersAtStart { get; private set; }
    public int Risen { get; private set; }
    public int Carrying => People.Count(p => p.Carrier && !p.Gone && !p.Dead);

    /// <summary>
    /// The silent carriers (<see cref="Carriers"/>), a few times a second: one alone with a sleeper rises
    /// a Husk where it stands and goes for them; one alone long enough with one of the town's own
    /// passes the worms on; past the set share, they all drop the act.
    /// </summary>
    readonly List<Vector3> _bare = new();

    void Worms(float dt)
    {
        if (_carried.Count != People.Count || (_wormsIn -= dt) > 0f) return;
        _wormsIn = WormsEvery;
        bool any = false;
        for (int i = 0; i < People.Count; i++)
        {
            Person p = People[i];
            Carried c = _carried[i];
            c.At = p.Pos;
            c.Out = !p.Dead && !p.Gone;
            c.Carrier = p.Carrier && !p.Dead && !p.Gone;
            any |= c.Carrier;
        }
        if (!any) return;
        _rise.Clear();
        _bare.Clear();
        foreach (var (who, feet) in _sleepers) if (who.Attackable) _bare.Add(feet);
        Carriers.Step(_places.Zone.Wildlife.Life.Data.Husks, _carried, _bare, WormsEvery, _rise);
        for (int i = 0; i < People.Count; i++) People[i].Carrier = _carried[i].Carrier && Husks.CanTurn(People[i].Looks);
        foreach (int i in _rise) Rise(People[i]);
    }

    /// <summary>A carrier drops the act: a Husk stands where they stood, in the wild sim, and they are gone from the town.</summary>
    void Rise(Person p)
    {
        WildSim sim = _life?.Sim;
        if (sim == null || p.Gone || p.Dead) return;
        Creature h = Seizing.Rise(sim, p, Hash.Of(Memory.Inst.SpawnSeed, (ulong)(People.IndexOf(p) + 1) * 7919UL));
        if (h == null) return;
        p.Carrier = false;
        Risen++;
        sim.Targets.Remove(p);
        h.Stir = 1f;
    }

    float _voiceIn = 2f;
    TickJob<Action> _rolling;
    /// <summary>What they are drawn with, worked out on a worker once they are rolled (drawn: on the clock, <see cref="BuildNext"/>).</summary>
    System.Threading.Tasks.Task _preparing;

    /// <summary>The world's tick its people are taken from their worker on (-1: none are being rolled) (tests).</summary>
    internal long PeopleDue => _rolling?.Due ?? -1;

    /// <summary>Everyone has been rolled (<see cref="TakeRoll"/>).</summary>
    bool Rolled => _rolling == null && (People.Count == 0 || People[0].Looks != null);

    /// <summary>Its node up and its people rolled: nothing from the world (a shot, a stir, a sign) reaches anyone before (<see cref="TakeRoll"/>).</summary>
    bool Up => _view != null && Rolled;

    /// <summary>
    /// The roll set on everyone on its tick, by the town's tick alone (never a drawn frame's): its worker only works it out, so nothing
    /// of anyone changes before (T1.11). What they are drawn with is worked out from then.
    /// </summary>
    void TakeRoll()
    {
        if (_rolling == null || !_rolling.Taken(_places.Zone.Tick)) return;
        if (_rolling.Task.IsFaulted) _places.Zone.Fault($"the townsfolk of {Memory.Site.Name}", _rolling.Task.Exception);
        else _rolling.Task.Result();
        _rolling = null;
        if (People.Count > 0 && People[0].Looks != null)
            _preparing = _places.Zone.Generation.Run(_ => GalHack.Testing.AllocMeter.Measure("town bodies", () =>
            {
                foreach (Person p in People) p.Ready = PersonView.Prepare(p.Rig);
            }));
    }

    /// <summary>A body's act has to hold this long before another may start, s; it eases in and out at this rate a second.</summary>
    const float ActHold = 1.4f, ActEase = 3.5f;
    /// <summary>Faster than this (m/s) they are under way, not standing about: no slumped act is held, so none is left by the time they are past a walk.</summary>
    const float Afoot = 0.6f;
    /// <summary>Aimed at inside this angle, no longer outside the wider one (so the edge never flickers); within this reach, m.</summary>
    static readonly float AimIn = MathF.Cos(Mathf.DegToRad(5f)), AimOut = MathF.Cos(Mathf.DegToRad(10f));
    const float AimReach = 32f, GreetIn = 11f, GreetRearm = 22f, StartleIn = 4.5f;

    /// <summary>Gesture flickers across the whole town (tests).</summary>
    public int Flickers => People.Sum(p => p.Flickers);

    /// <summary>
    /// What each body says to you, without words, chosen by state, role and mood (the role's
    /// reactions are data): a gun on them puts unarmed hands up, a peaceful approach gets a wave (or
    /// a guard's warning, a trader's wares, a raider's taunt), coming up on them suddenly makes them
    /// start, and running for cover is panic. Every change eases in and out, holds long enough to
    /// read, and the aim test has an inner and an outer edge, so nothing flickers.
    /// </summary>
    void Acts(Person p, Vector3 player, Vector3 eye, Vector3 look, float away, float dt)
    {
        Figure f = p.Figure;
        Vector3 to = p.Pos + Vector3.Up * f.Height * 0.6f - eye;
        float along = to.LengthSquared() > 0.01f ? look.Dot(to.Normalized()) : 0f;
        p.Covered = away < AimReach && along > (p.Covered ? AimOut : AimIn);
        bool armed = Weapons.Armed(f.Prop);
        bool peaceful = Memory.Mood != Mood.Hostile;
        if (away > GreetRearm) p.Greeted = false;
        // Coming up close out of nowhere: a start, before anything else.
        if (away < StartleIn && !p.Close && !p.Greeted) { p.StartleFor = 0.9f; Speak(p, VoiceMood.Murmur); }
        p.Close = away < StartleIn + 1.5f;
        p.StartleFor = MathF.Max(0f, p.StartleFor - dt);
        BodyAct want = BodyAct.None;
        if (p.Fleeing) want = p.Spot == p.Refuge && p.Now < 0.3f && (p.Path == null || p.Step >= p.Path.Count) ? BodyAct.Cower : BodyAct.Panic; // (there: cowering)
        else if (p.Halt > 0f && !p.Holding) want = BodyAct.Warn; // stop there
        else if (p.AnswerFor > 0f && _clock >= p.AnswerAt)
        {
            // Answering your gesture, facing you (or where you pointed).
            p.AnswerFor -= dt;
            want = p.Answer;
            p.Greeted = true;
            Vector3 d = (p.LookFor > 0f ? p.LookAt : player) - p.Pos;
            p.Yaw = Mathf.LerpAngle(p.Yaw, MathF.Atan2(-d.X, -d.Z), MathF.Min(1f, dt * 4f));
        }
        else if (p.ShooFor > 0f && p.Threat != null)
        {
            // Waving a pest off: face it, the back of the hand at it.
            want = BodyAct.WaveOff;
            Vector3 d = Local(_places.Zone.Wildlife.WorldOf(p.Threat)) - p.Pos;
            p.Yaw = Mathf.LerpAngle(p.Yaw, MathF.Atan2(-d.X, -d.Z), MathF.Min(1f, dt * 4f));
        }
        else if (p.StartleFor > 0f) want = f.Startled;
        else if (p.Covered && (!armed || f.Aimed != BodyAct.HandsUp) && p.Aim < 0f) want = f.Aimed;
        else if (peaceful && !p.Greeted && away < GreetIn && !p.Sitting && p.Now < 0.6f)
        {
            p.Greeted = true;
            p.ActHeld = 0f;
            // The first to react sets the tone; the rest mostly follow, each a little their own.
            var own = Rng.For(Memory.Inst.SpawnSeed, "stance", People.IndexOf(p));
            Stance stance = _setTone ?? _temper?.PersonStance(own) ?? Stance.Welcoming;
            // How you stand with them colours it: cold to one they've cause to fear, warm to a friend; one you robbed never warms.
            stance = Temper.ByStanding(stance, p.Robbed ? MathF.Min(Standing, StandingWary - 1f) : Standing, p.Figure.Role is PersonRole.Guard or PersonRole.Lawman);
            if (_setTone != null && own.Chance(0.2f)) stance = _temper.PersonStance(own);
            _setTone ??= stance;
            want = Temper.ActFor(stance, f.Approach);
            Speak(p, VoiceMood.Murmur);
        }
        else if (p.Act is BodyAct.Greet or BodyAct.Present or BodyAct.Warn or BodyAct.Taunt && p.ActHeld < 2.6f && away < GreetRearm) want = p.Act;
        if (want == BodyAct.None && !p.Sitting && p.Now < 0.6f) want = MoodAct(p);
        // A child at ease plays, on and off.
        if (want == BodyAct.None && peaceful && f.Stage == LifeStage.Child && p.Now < 0.2f && !p.Sitting && MathF.Sin(_clock * 0.23f + p.Spot) > 0.1f) want = BodyAct.Play;
        // Under way, never a slump: one on the run from a fright panics, anyone else drops it, and quickly.
        bool running = p.Now > Afoot, slumped = running && p.Act is BodyAct.Cower or BodyAct.Grieve or BodyAct.Startle;
        if (running && want is BodyAct.Cower or BodyAct.Grieve or BodyAct.Startle) want = p.Fleeing ? BodyAct.Panic : BodyAct.None;
        if (want == BodyAct.HandsUp && p.Wanted != BodyAct.HandsUp) Speak(p, _rng.Float() < 0.5 ? VoiceMood.Whisper : VoiceMood.Cry);
        // A new act waits for the old one to have held, then the old eases out before the new eases in.
        if (want != p.Wanted && (p.ActHeld >= ActHold || p.Wanted == BodyAct.None || want is BodyAct.Panic or BodyAct.Startle || slumped)) p.Wanted = want;
        p.ActHeld += dt;
        if (p.Act != p.Wanted)
        {
            p.ActAmount = MathF.Max(0f, p.ActAmount - dt * ActEase * (p.Wanted is BodyAct.Startle ? 3f : slumped ? 1.6f : 1f));
            if (p.ActAmount <= 0f)
            {
                if (p.Wanted != BodyAct.None)
                {
                    p.ActChanges++;
                    if (p.Wanted == p.Before && _clock - p.LastChange < 1f) p.Flickers++;
                    p.Before = p.Act == BodyAct.None ? p.Before : p.Act;
                    p.LastChange = _clock;
                }
                p.Act = p.Wanted;
                p.ActHeld = 0f;
            }
        }
        else if (p.Act != BodyAct.None) p.ActAmount = MathF.Min(1f, p.ActAmount + dt * ActEase * (p.Act == BodyAct.Startle ? 3f : 1f));
        // Hands up, they face you; close in on them and they cower.
        if (p.Act is BodyAct.HandsUp or BodyAct.Warn or BodyAct.Taunt or BodyAct.Greet or BodyAct.Startle)
        {
            Vector3 d = player - p.Pos;
            p.Yaw = Mathf.LerpAngle(p.Yaw, MathF.Atan2(-d.X, -d.Z), MathF.Min(1f, dt * 3f));
        }
        if (p.Act == BodyAct.HandsUp && away < 3f && !running) p.Wanted = BodyAct.Cower;
    }

    void Speak(Person p, VoiceMood mood)
    {
        Vector3 at = World(p.Pos + Vector3.Up * p.Figure.Height * 0.9f);
        _places.Zone.Wildlife.Sound(Vector3.Zero, a => a.Say(p.Looks, mood, at));
    }

    /// <summary>
    /// The sound of the place, one voice at a time and only near you: people at ease murmur, a
    /// frightened one whispers or cries, whoever turns on you shouts.
    /// </summary>
    void Voices(Vector3 player, float dt)
    {
        if ((_voiceIn -= dt) > 0f) return;
        _voiceIn = 0.9f + _rng.Float() * 2.4f;
        Person who = null;
        float best = 26f * 26f;
        foreach (Person p in People)
        {
            if (p.Dead || p.Asleep || p.Looks == null) continue;
            float d = (player - p.Pos).LengthSquared() * (0.6f + _rng.Float());
            if (d < best) { best = d; who = p; }
        }
        if (who == null) return;
        if (Vocalise(who)) return;
        VoiceMood mood = who.Aim >= 0f ? VoiceMood.Shout
            : who.Fleeing ? (_rng.Float() < 0.5 ? VoiceMood.Cry : VoiceMood.Whisper)
            : Memory.Mood == Mood.Hostile ? VoiceMood.Shout : VoiceMood.Murmur;
        if (mood == VoiceMood.Shout && who.Figure.Stage == LifeStage.Child) mood = VoiceMood.Cry;
        Vector3 at = World(who.Pos + Vector3.Up * who.Figure.Height * 0.9f);
        _places.Zone.Wildlife.Sound(Vector3.Zero, a => a.Say(who.Looks, mood, at));
    }

    /// <summary>Builds what they're drawn with: a few at a time, so a town coming into view never costs a whole frame.</summary>
    void MakeBody(Person p)
    {
        // Posed in the frame, not the tick (PoseFrame): drawn as posed, never eased between ticks.
        // (Unseen until first posed: an unposed body would stand at the place's origin.)
        p.View = _places.Zone.Wildlife.Dressed(new PersonView { Name = $"{p.Role} {People.IndexOf(p)}", PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off, Visible = false });
        _view.AddChild(p.View);
        p.View.Build(p.Rig, p.Ready);
        p.Ready = null;
        GroundBody(p);
        Arm(p); // the weapon's model goes into their hand a frame later (BuildNext)
    }

    /// <summary>This world's form of the friendly gestures.</summary>
    int? _style;
    float _clock;

    /// <summary>
    /// Their body where they are now, this far from you (dt: the time since they were last posed): owed, and posed once a drawn
    /// frame (<see cref="PoseFrame"/>) with all the time since. A slow frame's two or three ticks posed the same bodies over and
    /// over, and only the last of them was ever drawn. Those due less often far off (<see cref="Due"/>) are owed less often.
    /// </summary>
    void Pose(Person p, int who, float away, float dt)
    {
        Ease(p, dt);
        Owe(p, who, away, dt);
    }

    /// <summary>The sim's, read by its falls, fights and turns, drawn or not: seated, the weapon up through the burst too, and the time left looking where they were shown.</summary>
    static void Ease(Person p, float dt)
    {
        p.Seated = Mathf.MoveToward(p.Seated, p.Sitting ? 1f : 0f, 2.5f * dt);
        p.Raised = Mathf.MoveToward(p.Raised, p.Aim >= 0f || p.Holding || p.Pending > 0 ? 1f : 0f, 3f * dt);
        p.LookFor = MathF.Max(0f, p.LookFor - dt);
    }

    /// <summary>A pose owed their body, for the next drawn frame (<see cref="PoseFrame"/>).</summary>
    static void Owe(Person p, int who, float away, float dt)
    {
        p.PoseOwed += dt;
        p.PoseAway = away;
        p.PoseWho = who;
    }

    public sealed partial class Person
    {
        /// <summary>Time since they were last posed, how far from you they were when it came due, and their index (-1: nothing owed).</summary>
        internal float PoseOwed, PoseAway;
        internal int PoseWho = -1;
    }

    /// <summary>
    /// Once a drawn frame, before the draw: every body owed a pose, posed. One out of sight (outside the view, with room for its
    /// size) and whose shadow can't reach into it waits, its time kept for when it comes back: what can't be seen isn't posed.
    /// </summary>
    int _frame;

    /// <summary>How many drawn frames apart a body this far off is posed: a few times a second past 150 m, and past the far range held, re-posed twice a second.</summary>
    int PoseFrames(float away) => away < 15f ? 1 : away < 30f ? 2 : away < 60f ? 3 : away < 150f ? 4 : away < _places.Zone.Wildlife.View.PeopleFar ? 8 : 30;

    void PoseFrame()
    {
        if (!Up) return;
        _frame++;
        Camera3D eye = GalHack.View.Viewer.Of(_view); // none: no viewer, so only those that must be are posed
        Godot.Collections.Array<Plane> frustum = eye?.GetFrustum();
        Vector3 toSun = _places.Zone.Sky?.ToSun ?? Vector3.Up;
        // Where a body's shadow falls, from its top (the sun's way along the ground, as far as a low sun throws it).
        Vector3 shadow = toSun.Y > 0.05f ? new Vector3(-toSun.X, 0f, -toSun.Z) / toSun.Y * 2f : Vector3.Zero;
        if (shadow.LengthSquared() > 25f * 25f) shadow = shadow.Normalized() * 25f;
        for (int i = 0; i < People.Count; i++)
        {
            Person p = People[i];
            // (What they hold or carry goes with the pose carried between their poses.)
            if (p.View is { Visible: true } && p.PoseAway < p.View.FarRange && p.View.Glide()) // (held past the far range: nothing eased between)
            {
                PoseWeapon(p);
                PoseSack(p);
            }
            if (p.PoseWho < 0) continue;
            // (A fighter's aim and blows, and a body still falling, are read off the pose: always posed. So is a body never yet
            // posed: built out of sight, it dissolves in there and stands where they are, not first shown as they come into view.)
            bool needed = p.Engaged || p.Dead && !p.Laid || p.View is { Drawn: null };
            // (Out of sight both where they are and where they were last drawn: a body left drawn in view is posed on from there.)
            if (!needed && p.View != null && (frustum == null || !InSight(eye, frustum, World(p.Pos), shadow)
                && !(p.View.Drawn != null && p.Rig != null && InSight(eye, frustum, p.View.GlobalTransform * p.Rig.ChestPoint, shadow)))) continue;
            // Further off, posed every few frames with the time between (as their steps already are, Due): a body 40 m off is a
            // few dozen pixels tall.
            if (!needed && (_frame + i) % PoseFrames(p.PoseAway) != 0) continue;
            float dt = p.PoseOwed;
            int who = p.PoseWho;
            p.PoseOwed = 0f;
            p.PoseWho = -1;
            if (Shown(p, p.PoseAway, dt)) PoseBody(p, who, dt);
        }
    }

    /// <summary>A body at these feet (world) in the view, or close to the eye, or its shadow in the view: 2 m round it either way.</summary>
    static bool InSight(Camera3D eye, Godot.Collections.Array<Plane> frustum, Vector3 feet, Vector3 shadow)
    {
        Vector3 middle = feet + Vector3.Up * 0.9f;
        if (middle.DistanceSquaredTo(eye.GlobalPosition) < 8f * 8f) return true;
        return Inside(frustum, middle, 2f) || shadow != Vector3.Zero && Inside(frustum, feet + shadow * 0.5f, shadow.Length() * 0.5f + 2f);
    }

    /// <summary>A sphere touching the view (the planes face out of it).</summary>
    static bool Inside(Godot.Collections.Array<Plane> frustum, Vector3 at, float radius)
    {
        foreach (Plane plane in frustum)
            if (plane.DistanceTo(at) > radius) return false;
        return true;
    }
    /// <summary>Whether their body shows at all (not away on a run, not beyond the far range), faded in and out at its edges.</summary>
    bool Shown(Person p, float away, float dt)
    {
        if (p.View == null) return false;
        bool shows = p.View.Fade(away, dt);
        if (p.View.Visible != shows) p.View.Visible = shows;
        return shows;
    }

    /// <summary>What someone's raised weapon is aimed at, in the place's frame: what they fight (a danger, else you: Town.Combat), else a stray they're seeing off; null otherwise.</summary>
    Vector3? AimedAt(Person p)
    {
        if (p.Threat is { Dead: false, Removed: false } c && (p.Facing > 0f || !p.Engaged)) return Local(_places.Zone.Wildlife.WorldOf(c) + Vector3.Up * Arming.Chest(c));
        return p.Engaged && Nearest(p.Pos, fought: true, out Vector3 at) != null ? at + Vector3.Up * 1.15f : null;
    }

    /// <summary>What a body is doing as far as its pose goes: a change of it blends the pose (<see cref="PersonView.Sync(Vector3, float, float, int)"/>).</summary>
    static int PoseKey(Person p) =>
        (int)p.Act | (p.Now > 0.05f ? 1 : 0) << 8 | (p.Sitting ? 1 : 0) << 9 | (p.Dead ? 1 : 0) << 10 | (p.Asleep ? 1 : 0) << 11
        | (p.Fleeing ? 1 : 0) << 12 | (p.StunFor > 0f ? 1 : 0) << 13 | (p.Working ? 1 : 0) << 14 | (p.Aim >= 0f || p.Holding ? 1 : 0) << 15;

    void PoseBody(Person p, int who, float dt)
    {
        p.View.SyncFar(p.Pos, p.Yaw);
        bool moving = p.Now > 0.05f;
        float t = _clock + who * 1.7f;
        p.Bent = Mathf.MoveToward(p.Bent, !moving && p.Working && !p.Sitting ? (p.Job == PersonRole.Medic ? 0.6f : 1f) : 0f, 2f * dt);
        // Looks at you if you're close and in front of them; otherwise glances about now and then.
        float look = MathF.Sin(t * 0.31f) > 0.55f ? MathF.Sin(t * 1.1f) * 0.9f : 0f;
        Vector3 toPlayer = Nearest(p.Pos, fought: false, out Vector3 you) != null ? you - p.Pos : Vector3.One * 1e3f, toShown = p.LookAt - p.Pos;
        // Shown somewhere (a shot heard, where you pointed): there.
        if (p.LookFor > 0f) look = Mathf.Clamp(Mathf.AngleDifference(p.Yaw, MathF.Atan2(-toShown.X, -toShown.Z)), -1.25f, 1.25f);
        else if (toPlayer.LengthSquared() < 100f)
        {
            float off = Mathf.AngleDifference(p.Yaw, MathF.Atan2(-toPlayer.X, -toPlayer.Z));
            if (MathF.Abs(off) < 1.25f) look = off;
        }
        p.HeadYaw = Mathf.Lerp(p.HeadYaw, look, 0.08f);
        // Their stride keeps to how they really go (held, bumped or parted from someone, not how they mean to).
        Pace pace = p.Rig.Pace;
        pace.Note(p.Pos, new Vector3(-MathF.Sin(p.Yaw), 0f, -MathF.Cos(p.Yaw)), dt);
        p.Rig.Drive(p.Posed = new Gesture
        {
            Feet = p.Pos,
            Yaw = p.Yaw,
            Speed = p.Swimming ? MathF.Max(pace.Speed, 1.1f) : pace.Speed, // (swimming, the sleeper's stroke: never still)
            Walked = pace.Walked,
            Travels = !p.Swimming,
            Sit = p.Seated,
            Work = p.Bent,
            Aim = p.Raised,
            AimAt = p.Raised > 0.05f ? AimedAt(p) : null,
            Look = p.HeadYaw,
            Down = MathF.Max(p.Down, p.Slept),
            Dead = p.Dead,
            Loosed = p.Kit is { Loaded: <= 0 },
            Crouch = p.Crouched,
            Strike = p.Strike,
            Act = p.Engaged && p.Raised > 0.05f && p.Kit is { Strike: false } ? BodyAct.None : p.Act, // (a gesture never takes a hand off a gun being fired)
            ActAmount = p.ActAmount,
            ActAt = p.Pos + new Vector3(-MathF.Sin(p.Yaw), 0f, -MathF.Cos(p.Yaw)) * 2f + Vector3.Up * 0.9f,
            Clock = t,
            Style = _style ??= Gestures.FriendlyStyle(_places.Zone.Wildlife.Life.World.Seed),
            Far = p.PoseAway >= 30f && !p.Engaged,
        });
        if (p.Swimming) LayOut(p);
        p.View.Sync(p.Pos, p.Yaw, p.Now, PoseKey(p));
        PoseWeapon(p);
        PoseSack(p);
        p.View.Hurt(p.Hurt / 0.4f);
    }
}
