using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Stars;
using GalHack.Structures;
using Godot;
using PlanetSurface.Skies;
using PlanetSurface.World;
using Slice.Items;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Orbit;

/// <summary>
/// The fold drive: a jump from one star to another chosen on the galaxy map (docs/solar-systems.md section 8), carried by
/// the one jump sequence the warp drive uses too (<see cref="Jump"/>).
///
/// <para><b>The rules.</b> A powered fold drive block on a Flight structure (any that fits it and can power it, owner
/// 22 Nov), out in space with its shield down, a star within its best block's reach (T1 about 30 LY, T2 60), and fold
/// crystal in its core storage for the distance, about one a light year (power.json; the drive burns it as its spool
/// ends).</para>
///
/// <para><b>The destination</b> is the target star's system, from its catalogue entry by the start system's own recipe
/// (<see cref="StarProfile.Of"/>), and the space round its star (a groundless <see cref="OrbitZone"/>, as a warp to a
/// star has), with the galaxy's sky baked from there: all of it off the main thread from the moment the drive spools,
/// then set up a piece a tick. The tunnel lasts until it is there. It arrives in orbit of the target star, clear of it at
/// its high orbit on the side facing the star it came from, nose to it, the system's worlds where the one clock has them.</para>
///
/// <para><b>The system left.</b> The start system waits parked, as a world's surface waits under its orbit: every zone of
/// it out of processing and physics, dark, silent and hidden, exactly as left. Any other system's zones are freed whole
/// with its sky, and what was left in them waits in the ledger (<see cref="ZoneLedger.Placing"/>) to be put back on the
/// next visit.</para>
/// </summary>
public partial class Spaceflight
{
    /// <summary>The fold drive's function (power.json's drives, the blocks' function).</summary>
    public const string FoldDrive = "fold-drive";

    /// <summary>A system out among the stars (not the start's): its star, model, light, sky and the zones made in it.</summary>
    public sealed class Abroad
    {
        public int Star;
        public StarSystem System;
        public SkySystem Light;
        public SystemShare Share;
        public GalaxySky Stars;
        public BodySurfaces Surfaces;
        public readonly List<OrbitZone> Orbits = new();

        /// <summary>Every zone of it: its orbits and the surfaces in them.</summary>
        public IEnumerable<SurfaceZone> Zones => Orbits.SelectMany(o => o.Bodies.Select(c => c.Surface).Where(s => s != null).Prepend<SurfaceZone>(o));
    }

    /// <summary>The system you are in when it isn't the start's, or null at home.</summary>
    public Abroad Away { get; private set; }

    /// <summary>The system a fold under way is making, till it arrives or is called off.</summary>
    Abroad _coming;

    /// <summary>The galaxy's sky as it stands from where you are: the start world's at home, the star's own out there.</summary>
    public GalaxySky Stars => Away?.Stars ?? Game.Surface?.Sky?.Stars;

    /// <summary>The start's star in the catalogue.</summary>
    public int HomeStar => Game.Place.Star;

    /// <summary>The start system: the one its star's search found, carrying the start's set.</summary>
    public StarSystem HomeSystem => Game.Place.System;

    /// <summary>What every star of the galaxy holds, the start's system among them: the one way any star's system is had.</summary>
    public StarProfile Profile => _profile ??= new StarProfile(Game.Place);
    StarProfile _profile;

    /// <summary>The star whose system you are in.</summary>
    public int StarHere => Away?.Star ?? HomeStar;

    /// <summary>The system you are in.</summary>
    public StarSystem SystemHere => Away?.System ?? HomeSystem;

    /// <summary>What the system you are in gives a body of it made as a world, and the far looks its skies share.</summary>
    SystemShare ShareFor(Orbiter body) => Away != null ? Away.Share with { Body = body } : Game.Place.Share(body);
    BodySurfaces SurfacesHere => Away != null ? Away.Surfaces : Game.Surface.Sky.Surfaces;

    /// <summary>The start system's zones wait parked while you are out among the stars.</summary>
    public bool HomeParked { get; private set; }

    /// <summary>Whether a zone is one of a system out among the stars (freed when that system is left).</summary>
    public bool IsAbroad(SurfaceZone z) => Away != null && Away.Zones.Contains(z);


    /// <summary>A star's distance from where you are, LY.</summary>
    public float LightYearsTo(int star) => N.Vector3.Distance(Stars.Galaxy.Stars[star].Position, Stars.Galaxy.Stars[StarHere].Position);

    /// <summary>The fold crystal a jump to a star burns (whole crystals, about one a light year).</summary>
    public int CrystalTo(int star) => Game.Zone.Data.Power.Drives[FoldDrive].Burn(LightYearsTo(star));

    /// <summary>What you fold in: the Flight structure you pilot, or null.</summary>
    public Vessel Folder() => WarpCarrier;

    /// <summary>
    /// Why a structure can't fold to a star now, as the console shows it, or null if it can: SPOOLING or IN FOLD, NOT PILOTING,
    /// NOT FITTED, NOT IN FLIGHT, NOT IN SPACE, HERE, SHIELDS UP, OUT OF RANGE, NO FUEL, NO POWER.
    /// </summary>
    public string FoldFault(Vessel v, int star)
    {
        if (Jumping?.Running == true) return Jumping.Holding ? "IN FOLD" : "SPOOLING";
        if (v == null) return "NOT PILOTING";
        if (v.Power.Range(FoldDrive) is not { } range) return "NOT FITTED";
        if (v.Structure.Mode != CoreMode.Flight) return "NOT IN FLIGHT";
        if (!Game.InOrbit || Band < 1f) return "NOT IN SPACE";
        if (star < 0 || star == StarHere) return "HERE";
        if (v.Power.ShieldUp) return "SHIELDS UP";
        float ly = LightYearsTo(star);
        if (v.Power.JumpReach(FoldDrive) < ly) return "OUT OF RANGE";
        if (range.Reach < ly) return "NO FUEL";
        if (v.Power.Supply <= 0) return "NO POWER";
        return null;
    }

    /// <summary>
    /// Starts a fold to a star: the drive spools and the destination starts being made. Null once it spools; else what
    /// stops it. By the jump key (<see cref="JumpKey"/>), with a star the one target (section 8 item 16).
    /// </summary>
    public string FoldTo(int star)
    {
        Vessel v = Folder();
        string fault = FoldFault(v, star);
        if (fault != null) return fault;
        return StartJump(v, FoldDrive, LightYearsTo(star), Rules.Fold.Tunnel, new FoldDestination(this, star));
    }

    /// <summary>Every fold arrived so far (tests read these).</summary>
    public IEnumerable<Jump> Folds => Jumps.Where(j => j.Drive == FoldDrive && j.Now == Jump.Stage.Done);

    /// <summary>A fold's destination: the target star's system and the space round its star, made on the spool.</summary>
    sealed class FoldDestination : IJumpDestination
    {
        readonly Spaceflight _f;
        readonly int _star, _from;
        Task<StarSystem> _system;
        Abroad _away;
        OrbitZone _zone;
        bool _arrived, _made, _warmed;

        public FoldDestination(Spaceflight flight, int star)
        {
            _f = flight;
            _star = star;
            _from = flight.StarHere;
        }

        public string Name => _f.Stars.Galaxy.Name(_star);

        public SurfaceZone Zone => _zone;

        /// <summary>What letting go of the system left took on the main thread, ms (tests read it).</summary>
        public double LeftMs { get; private set; }

        public void Begin(Spaceflight flight)
        {
            StarProfile profile = flight.Profile;
            int star = _star;
            _system = Task.Run(() => profile.System(star));
        }

        /// <summary>The longest one tick of making it took on the main thread, ms, and what it was doing then (tests print it).</summary>
        public double WorstStageMs { get; private set; }
        public string WorstStage { get; private set; } = "";

        public bool Step(Spaceflight flight)
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            string stage = "waiting";
            try { return StepOnce(flight, ref stage); }
            finally
            {
                double ms = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                if (ms > WorstStageMs) (WorstStageMs, WorstStage) = (ms, stage);
            }
        }

        bool StepOnce(Spaceflight flight, ref string stage)
        {
            if (_zone == null)
            {
                if (!_system.IsCompleted) return false;
                if (_system.IsFaulted) throw new InvalidOperationException($"{Name}'s system failed to build", _system.Exception);
                stage = _away == null ? "its sky and light" : _away.Surfaces == null ? "its far looks' array" : "its zone";
                MakeSpace(flight, _system.Result); // a piece a tick: its sky, its far looks' array, its zone
                return false;
            }
            // One thing a tick: the sky's textures go up one a tick, and nothing else rides on that tick.
            if (_away is { Stars.Ready: false } a)
            {
                stage = "the sky's textures";
                bool busy = a.Stars.Uploading;
                a.Stars.Poll();
                if (busy || a.Stars.Uploading) return false;
            }
            stage = "a far look";
            _away?.Surfaces?.Pump();
            if (!_zone.IsInsideTree())
            {
                if (!_zone.Prepared) return false;
                stage = "into the scene";
                flight.Game.AddWorld(_zone);
                flight._laidOut.Add(_zone); // arrived in over the band: its wrecks as they are
                return false;
            }
            if (!_zone.Ready)
            {
                stage = "setting up";
                _zone.BuildStep();
                return false;
            }
            if (!_warmed && flight.Jumping is { Holding: true, InTunnel: >= CoverFrom })
            {
                // Its far looks drawn once behind the tunnel's cover, so their shaders are ready for the arrival's first frame
                // (it compiled 26 of them there: 100 ms on the minimum spec).
                _warmed = true;
                stage = "warming its looks";
                _zone.Space.ShowBodies(true);
            }
            return (_away?.Stars.Ready ?? true) && _warmed;
        }

        /// <summary>The space round the star: at home the start system's own (a warp's to the star), out there a new system's.</summary>
        void MakeSpace(Spaceflight flight, StarSystem system)
        {
            if (_star == flight.HomeStar)
            {
                _zone = flight.OrbitOf(system.Star);
                if (_zone == null)
                {
                    _made = true;
                    _zone = flight.StarSpace(system.Star, null, Facing(flight, system));
                }
                return;
            }
            Galaxy galaxy = flight.Stars.Galaxy;
            if (_away == null)
            {
                SkySystem light = SkySystem.For(system.Home.Spec);
                _away = new Abroad
                {
                    Star = _star, System = system, Light = light, Share = new SystemShare(galaxy, _star, system, system.Home, flight.Profile.Carried(_star)),
                    Stars = new GalaxySky(galaxy, _star, galaxy.SystemSeed(_star)), // baked on a worker from now
                };
                flight._coming = _away;
                return;
            }
            if (_away.Surfaces == null)
            {
                _away.Surfaces = new BodySurfaces(system.SeenFrom(system.Star), new D3(0, system.Star.Radius * 3.0, 0));
                return;
            }
            _zone = flight.StarSpace(system.Star, _away, Facing(flight, system));
        }

        /// <summary>A point of the system's frame far out on the side facing the star it came from: its direction in the catalogue, turned into this system's frame.</summary>
        D3 Facing(Spaceflight flight, StarSystem system)
        {
            Galaxy galaxy = flight.Stars.Galaxy;
            N.Vector3 along = N.Vector3.Normalize(galaxy.Stars[_from].Position - galaxy.Stars[_star].Position);
            N.Vector3 inSystem = N.Vector3.Transform(along, N.Quaternion.Conjugate(SkyFrame.Tilt(flight.FrameSeed(_star))));
            return system.Position(system.Star, flight.Below.Sky.Days) + new D3(inSystem.X, inSystem.Y, inSystem.Z) * StarSystem.AuMetres;
        }

        /// <summary>In the star's high orbit, at its zone's centre (on the side that faced the star it came from when the zone was made), facing the star.</summary>
        public JumpArrival Arrival(Spaceflight flight, Vessel carrier)
        {
            OrbitZone o = _zone;
            o.Move();
            Celestial star = o.Home;
            N.Vector3 centre = star.Centre.ToNumerics();
            N.Vector3 at = flight.ClearOf(o, centre, Spaceflight.Toward(o), flight.HighOrbit(o, star), star);
            N.Quaternion turn = N.Quaternion.Normalize(Between(N.Vector3.Transform(-N.Vector3.UnitZ, carrier.Body.Rotation), N.Vector3.Normalize(centre - at)) * carrier.Body.Rotation);
            return new JumpArrival(o, at, turn);
        }

        public void Left(Spaceflight flight, SurfaceZone from)
        {
            _arrived = true;
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            Abroad left = flight.Away;
            flight.Away = _away;
            flight._coming = null;
            if (left != null) flight.FreeAbroad(left); // a star's system out there: freed whole
            if (left == null) flight.ParkHome(); // the start system: parked as it was
            if (_away == null) flight.HomeParked = false; // home's star: the start system's zones in play again (each still parked till you go to it)
            flight.Restore(flight.Away);
            flight.Game.SleepersFaction.Charts.Visited.Add(_star);
            flight.Game.Local.Progress.Discover("fold", 200, "folded to another star");
            LeftMs = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            GD.Print($"[fold: the system left {(left != null ? "freed" : _away != null ? "parked" : "in play again")} in {LeftMs:F1} ms; the longest tick making it {WorstStageMs:F1} ms, {WorstStage}]");
            (_away, _zone) = (null, null); // the jump's record keeps no hold on a system once it is let go of
        }

        public void Dropped(Spaceflight flight)
        {
            if (_arrived) return;
            flight._coming = null;
            if (_away != null) flight.FreeAbroad(_away);
            else if (_made) flight.Unmake(_zone, null);
            (_away, _zone) = (null, null);
        }
    }

    /// <summary>The seed the system's frame stands against the galaxy by (<see cref="SkyFrame.Tilt"/>): the start world's at home, the star's own elsewhere.</summary>
    public ulong FrameSeed(int star) => Stars.Galaxy.SystemSeed(star);

    /// <summary>
    /// The space round a body with no ground (a giant, the star, a belt) of the start system, or of a system out among the
    /// stars (<paramref name="away"/>): made to enter once it is set up, waiting parked till then. Its fixed centre is its high
    /// orbit (<see cref="HighOrbitOf"/>) on the side toward <paramref name="from"/>, a point of the system's frame: where it is arrived at.
    /// </summary>
    internal OrbitZone StarSpace(Orbiter body, Abroad away, D3 from)
    {
        StarSystem seen = (away?.System ?? HomeSystem).SeenFrom(body);
        double days = Below.Sky.Days;
        D3 toward = (from - seen.Position(body, days)).Normalized, inGlobe = seen.Orient(days).ToGlobe(toward);
        float high = body.Kind is OrbiterKind.GasGiant or OrbiterKind.Star ? HighOrbitOf(body, Warping) : 0f;
        var orbit = new OrbitZone(body, away?.System ?? HomeSystem, away?.Light ?? Game.Surface.Planet.Sky, Game.Surface.Data, Rules)
        {
            Centre = new N.Vector3((float)inGlobe.X, (float)inGlobe.Y, (float)inGlobe.Z) * high,
            Name = "Orbit" + (away == null ? "" : $"Star{away.Star}") + Charts.Tidy(body.Name).Replace(" ", ""), Settings = Game.Settings,
            View = Game, Visible = false, Surfaces = away?.Surfaces ?? Game.Surface.Sky.Surfaces,
        };
        orbit.Days = () => Below.Sky.Days;
        if (_orbits.Count == 0) _orbits.Add(Orbit); // the start world's first, before the orbit you fly in is ever another
        if (away != null) away.Orbits.Add(orbit);
        else _orbits.Add(orbit);
        return orbit;
    }

    // ---- The system left ---------------------------------------------------------------------

    /// <summary>Into the tunnel this long, s, its cover is all but whole: what is drawn from then on goes unseen.</summary>
    const double CoverFrom = 0.75;

    /// <summary>A zone out of play, its world parked, and hidden. A zone not in the scene yet runs nothing: only hidden.</summary>
    void PutAway(SurfaceZone z)
    {
        if (z.IsInsideTree()) OwnWorld.Of(z).Park();
        z.Visible = false;
    }
    /// <summary>Every zone of the start system out of play: as a world's surface waits under its orbit, its orbits and moons too.</summary>
    void ParkHome()
    {
        HomeParked = true;
        // No weather out there: the start world's wind and rain on every material stop (its weather sets them again once you are down).
        foreach (string w in new[] { "weather_wind", "weather_ground", "weather_flash" }) RenderingServer.GlobalShaderParameterSet(w, Vector4.Zero);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var took = new System.Text.StringBuilder();
        foreach (SurfaceZone z in HomeZones())
        {
            if (z is OrbitZone o)
            {
                o.Space.Show(false, 0f);
                o.Space.Light(0f);
                o.Space.ShowBodies(false);
                foreach (Celestial c in o.Bodies)
                    if (c.Globe != null) c.Globe.Visible = false;
            }
            PutAway(z);
            if (z is not OrbitZone) Mute(z); // a surface's sky and light off (an orbit's are its space sky's, off above)
            Silence(z);
            took.Append($"{z.Name} {watch.Elapsed.TotalMilliseconds:F1}, ");
            watch.Restart();
        }
        GD.Print($"[fold: parked {took}]");
    }

    /// <summary>The start system's zones: its world's surface, and every orbit made in it with the surfaces in them.</summary>
    IEnumerable<SurfaceZone> HomeZones()
    {
        yield return Game.Surface;
        foreach (OrbitZone o in Orbits)
        {
            if (Away != null && Away.Orbits.Contains(o)) continue;
            yield return o;
            foreach (Celestial c in o.Bodies)
                if (c.Surface != null && c.Surface != Game.Surface) yield return c.Surface;
        }
    }

    /// <summary>A system out among the stars, let go of whole: its zones out of play and freed, its sky's textures and far looks with them.</summary>
    void FreeAbroad(Abroad a)
    {
        foreach (Celestial c in a.Orbits.SelectMany(o => o.Bodies)) _leftAt.Remove(c); // where a world of it was left from holds it
        foreach (SurfaceZone z in a.Zones.ToList())
        {
            if (z is OrbitZone o && o.Space != null)
            {
                o.Space.Show(false, 0f);
                o.Space.Release();
            }
            foreach (object dead in _ids.Keys.Where(k => k is Vessel w && w.Zone == z || k is Lootable l && z.IsNodeReady() && z.Loot.All.Contains(l)).ToList()) _ids.Remove(dead);
            Free(z);
        }
        a.Orbits.Clear();
        a.Stars.Release();
        a.Surfaces?.Release();
    }

    /// <summary>
    /// Every sound under a zone left stopped, so nothing of a system left plays on: a slice of its tree a frame
    /// (<see cref="HushStep"/>), as a world's is tens of thousands of nodes and a walk of it all at once shows as a hitch.
    /// </summary>
    void Silence(Node zone) => _hush.Enqueue(zone);

    readonly Queue<Node> _hush = new();

    /// <summary>The nodes looked through a frame for sounds to stop.</summary>
    const int HushPerFrame = 2000;

    /// <summary>A slice of the zones left looked through, their sounds stopped (once a drawn frame).</summary>
    void HushStep()
    {
        for (int n = 0; n < HushPerFrame && _hush.TryDequeue(out Node node); n++)
        {
            if (!IsInstanceValid(node)) continue;
            switch (node)
            {
                case AudioStreamPlayer p: p.Stop(); break;
                case AudioStreamPlayer2D p: p.Stop(); break;
                case AudioStreamPlayer3D p: p.Stop(); break;
            }
            for (int i = 0, k = node.GetChildCount(); i < k; i++) _hush.Enqueue(node.GetChild(i));
        }
    }

    /// <summary>The zones left are still being looked through for sounds to stop (tests wait on it).</summary>
    public bool Hushing => _hush.Count > 0;

    // ---- What was left out among the stars --------------------------------------------------------

    /// <summary>Whether a ledger zone is one of a system out among the stars.</summary>
    public static bool IsStarZone(string zone) => zone != null && zone.StartsWith(ZoneLedger.Star, StringComparison.Ordinal);

    /// <summary>The ledger's zone name prefix for a system out among the stars.</summary>
    static string AbroadPrefix(int star) => ZoneLedger.StarZoneOf(star) + "/";

    /// <summary>The ledger keeps the records of every system out among the stars but the one you are in.</summary>
    bool KeptInLedger(string zone) => IsStarZone(zone) && (Away == null || !zone.StartsWith(AbroadPrefix(Away.Star), StringComparison.Ordinal));

    /// <summary>The totals of what is held: in play now, and kept in the ledger for systems out of play.</summary>
    (int Items, int Blocks) TotalsKept()
    {
        var (items, blocks) = ZoneLedger.Totals(Holders());
        var (keptItems, keptBlocks) = Ledger.KeptTotals();
        return (items + keptItems, blocks + keptBlocks);
    }

    /// <summary>
    /// What the ledger kept of a system's zones put back where it was, in each zone made so far: each structure from its
    /// blueprint at its place and turn with what it held and its rooms' air, each container with its contents, each under its record's id.
    /// </summary>
    void Restore(Abroad a)
    {
        if (a == null) return;
        foreach (SurfaceZone zone in a.Zones.ToList())
        foreach (var (id, type, claim, kept, items) in Ledger.KeptIn(ZoneName(zone)).ToList())
        {
            if (_ids.ContainsValue(id)) continue; // there already
            // Its place and turn were kept in its zone's frame body's own (an orbit's world moves when it is entered again).
            N.Vector3 kat = new(kept.At[0], kept.At[1], kept.At[2]);
            Vector3 at = (zone is OrbitZone o ? o.Home.ToWorld(kat) : kat).ToGodot();
            if (type == "structure" && kept.Blueprint != null)
            {
                Structure s = Blueprint.Load(kept.Blueprint, zone.Data.Catalogue, out List<string> errors); // its core brings its claim back
                if (s == null || errors.Count > 0) { GD.PrintErr($"fold: {id} didn't come back: {string.Join("; ", errors)}"); continue; }
                Vessel w = Vessel.Spawn(zone, s, at.ToNumerics(), 0f, landed: false);
                var kturn = new N.Quaternion(kept.Turn[0], kept.Turn[1], kept.Turn[2], kept.Turn[3]);
                w.Body.Rotation = zone is OrbitZone ot ? N.Quaternion.Normalize(ot.Home.Turn * kturn) : kturn;
                w.Binding.Teleport();
                w.Storage.AddAll(items);
                w.Restore(kept.Air, Game.Clock);
                _ids[w] = id;
            }
            // A container comes back with its claim; its label (an object reference) is lost until T3.1a gives things IDs.
            else if (type == "container" && zone.Loot.Spill(items, at, claim, null) is { } l) _ids[l] = id;
        }
    }

    /// <summary>
    /// Where a holder in a system out among the stars is, to be put back there: a structure's blueprint and turn, a
    /// container's place; in an orbit, in its own body's frame (the zone's fixed frame). A
    /// wreck of the orbit's own comes back from its plan, under the same id: none (its blueprint, saved at every commit
    /// out there, was 140 ms a fold).
    /// </summary>
    static ZoneLedger.Placing PlacingOf(object thing, SurfaceZone zone)
    {
        OrbitZone o = zone as OrbitZone;
        N.Vector3 Here(N.Vector3 p) => o != null ? o.Home.ToGlobe(p) : p;
        N.Quaternion Turned(N.Quaternion q) => o != null ? N.Quaternion.Normalize(N.Quaternion.Conjugate(o.Home.Turn) * q) : q;
        return thing switch
        {
            Vessel { Derelict: not null } => null,
            Vessel v when Turned(v.Body.Rotation) is var t => new ZoneLedger.Placing(Blueprint.Save(v.Structure), Floats(Here(v.Body.Position)), new[] { t.X, t.Y, t.Z, t.W }, v.AirRecords()),
            Lootable l => new ZoneLedger.Placing(null, Floats(Here(l.Position.ToNumerics())), null),
            _ => null,
        };
    }

    static float[] Floats(N.Vector3 p) => new[] { p.X, p.Y, p.Z };
}
