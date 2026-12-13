using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Physics.Engine;
using GalHack.Stars;
using GalHack.Structures;
using Godot;
using PlanetSurface.Skies;
using PlanetSurface.World;
using Slice.Surface;
using Slice.Vessels;
using Slice.Worlds;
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
/// its high orbit on the side of it its world's seed picks (the same zone every visit), nose to it, the system's worlds where the one clock has them.</para>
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

    /// <summary>
    /// The star system the local sleeper is in, by their own body's world (travel is theirs: the drives' reach and readouts, the sky
    /// and the maps go by it).
    /// </summary>
    public WorldManager.SystemInPlay YourSystem => Worlds.SystemOf(Game.Local.Body.Zone);

    /// <summary>The star whose system you are in.</summary>
    public int StarHere => YourSystem.Star;

    /// <summary>The system you are in.</summary>
    public StarSystem SystemHere => YourSystem.System;

    /// <summary>The galaxy's sky as it stands from where you are: the star's whose system you are in (none before the local sleeper wakes).</summary>
    public GalaxySky Stars => Game.Local == null ? null : YourSystem.Stars;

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
    public string FoldTo(int star, Vessel v = null)
    {
        v ??= Folder();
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
        readonly int _star;
        AwayMaking _making;

        public FoldDestination(Spaceflight flight, int star)
        {
            _f = flight;
            _star = star;
        }

        public string Name => _f.Stars.Galaxy.Name(_star);

        public SurfaceZone Zone => _making?.Zone;

        public void Begin(Spaceflight flight) => _making = new AwayMaking(flight, _star, system => system.Star);

        public bool Step(Spaceflight flight) => _making.Step(flight);

        /// <summary>In the star's high orbit, at its zone's centre (on the side of it its world's seed picks), facing the star.</summary>
        public JumpArrival Arrival(Spaceflight flight, Vessel carrier)
        {
            OrbitZone o = _making.Orbit;
            o.Move();
            Celestial star = o.Home;
            N.Vector3 centre = star.Centre.ToNumerics();
            N.Vector3 at = flight.ClearOf(o, centre, Spaceflight.Toward(o), flight.HighOrbit(o, star), star);
            N.Quaternion turn = N.Quaternion.Normalize(Between(N.Vector3.Transform(-N.Vector3.UnitZ, carrier.Body.Rotation), N.Vector3.Normalize(centre - at)) * carrier.Body.Rotation);
            return new JumpArrival(o, at, turn);
        }

        public void Left(Spaceflight flight, SurfaceZone from)
        {
            _making.Left(flight, from);
            flight.Game.Local.Progress.Discover("fold", 200, "folded to another star");
            _making = null; // the jump's record keeps no hold on a system once it is let go of
        }

        public void Dropped(Spaceflight flight)
        {
            _making?.Dropped(flight);
            _making = null;
        }
    }

    /// <summary>
    /// A star's system and the world of one of its bodies made for a jump there (a fold's to its star, a teleport's to a pad out among the
    /// stars), a piece a tick from the moment it starts: the system's model off the main thread, then, for a system not in play, its sky and
    /// light and its far looks' array, then the body's world by the world manager's one making of it, and its far looks drawn once behind
    /// the tunnel's cover. Arrived, the system left goes as a fold's does (<see cref="Left"/>).
    /// </summary>
    sealed class AwayMaking
    {
        readonly int _star;
        readonly Func<StarSystem, Orbiter> _body;
        readonly Task<StarSystem> _system;
        WorldManager.SystemInPlay _away;
        Making _making;
        bool _arrived, _asked, _made, _warmed;

        /// <summary>The body's orbit world, once made.</summary>
        public OrbitZone Orbit { get; private set; }

        /// <summary>The zone it arrives in, once known: the body's orbit world, made or being made.</summary>
        public OrbitZone Zone => Orbit ?? _making?.Orbit;

        /// <summary>The body it goes to, once the system's model is made.</summary>
        public Orbiter Body => _system.IsCompletedSuccessfully ? _body(_system.Result) : null;

        public AwayMaking(Spaceflight flight, int star, Func<StarSystem, Orbiter> body)
        {
            _star = star;
            _body = body;
            StarProfile profile = flight.Worlds.Profile;
            _system = Task.Run(() => profile.System(star));
        }

        /// <summary>The longest one tick of making it took on the main thread, ms, and what it was doing then (tests print it).</summary>
        public double WorstStageMs { get; private set; }
        public string WorstStage { get; private set; } = "";

        /// <summary>One piece of making it, on the main thread: true once it can be entered.</summary>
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
            if (!_asked)
            {
                if (!_system.IsCompleted) return false;
                if (_system.IsFaulted) throw new InvalidOperationException($"star {_star}'s system failed to build", _system.Exception);
                stage = _away == null ? "its sky and light" : _away.Surfaces == null ? "its far looks' array" : "its zone";
                MakeSpace(flight, _system.Result); // a piece a tick: its sky, its far looks' array, then the body's zone asked for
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
            if (Orbit == null)
            {
                bool made = _making.Step();
                stage = flight.Worlds.Doing ?? "its zone";
                if (!made) return false;
                Orbit = _making.Orbit;
            }
            if (!_warmed && flight.Jumping is { Holding: true, InTunnel: >= CoverFrom })
            {
                // Its far looks drawn once behind the tunnel's cover, so their shaders are ready for the arrival's first frame
                // (it compiled 26 of them there: 100 ms on the minimum spec).
                _warmed = true;
                stage = "warming its looks";
                Orbit.Space.ShowBodies(true);
            }
            return (_away?.Stars.Ready ?? true) && _warmed;
        }

        /// <summary>
        /// The space round the body, by the world manager's one making of it: in a system in play (the start system, a warp's to the
        /// star), else in a new system, made a piece a tick (its sky and light, its far looks' array) and into play first.
        /// </summary>
        void MakeSpace(Spaceflight flight, StarSystem system)
        {
            WorldManager worlds = flight.Worlds;
            WorldManager.SystemInPlay inPlay = _away ?? worlds.SystemAt(_star);
            if (inPlay == null)
            {
                Galaxy galaxy = flight.Stars.Galaxy;
                SkySystem light = SkySystem.For(system.Home.Spec);
                _away = new WorldManager.SystemInPlay
                {
                    Star = _star, System = system, Light = light, Share = worlds.Profile.Share(_star, system.Home),
                    Stars = new GalaxySky(galaxy, _star, galaxy.SystemSeed(_star)), // baked on a worker from now
                };
                worlds.Add(_away); // in play from now, its things put back once the jump arrives
                return;
            }
            if (_away is { Surfaces: null })
            {
                _away.Surfaces = new BodySurfaces(system.SeenFrom(system.Star), new D3(0, system.Star.Radius * 3.0, 0));
                return;
            }
            _asked = true;
            Orbiter body = _body(inPlay.System);
            _making = worlds.Make(body, out _made);
            if (_making == null) Orbit = worlds.OrbitOf(body);
        }

        /// <summary>What letting go of the system left took on the main thread, ms (tests read it).</summary>
        public double LeftMs { get; private set; }

        /// <summary>Arrived: the system left goes as any other star's arrival has it go (<see cref="IntoSystem"/>).</summary>
        public void Left(Spaceflight flight, SurfaceZone from)
        {
            _arrived = true;
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            string fate = flight.IntoSystem(from, Orbit);
            LeftMs = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            GD.Print($"[away: the system left {fate} in {LeftMs:F1} ms; the longest tick making it {WorstStageMs:F1} ms, {WorstStage}]");
            (_away, _making, Orbit) = (null, null, null);
        }

        public void Dropped(Spaceflight flight)
        {
            if (_arrived) return;
            WorldManager worlds = flight.Worlds;
            if (_away != null) worlds.FreeSystem(_away); // a new system: it goes whole, what was still being made with it too
            else if (_made) worlds.Unmake(_making); // the body's zone started for this jump: it goes with it
            (_away, _making, Orbit) = (null, null, null);
        }
    }

    /// <summary>
    /// The local sleeper has arrived from one star's system in another's (a fold, a teleport): the system arrived in is in play (its
    /// things put back from the ledger), and the system left goes: the start system parked as it was, any other freed whole unless a
    /// sleeper is still on it. What became of the system left, for the log.
    /// </summary>
    string IntoSystem(SurfaceZone from, SurfaceZone to)
    {
        WorldManager.SystemInPlay left = Worlds.SystemOf(from), here = Worlds.SystemOf(to);
        here.Arrived = true;
        bool home = left == Worlds.Home && here != left;
        if (home) ParkHome(); // the start system: parked as it was
        Worlds.FreeUnheld(); // every star's system out there that no sleeper is on: freed whole
        if (here == Worlds.Home) Worlds.HomeParked = false; // home's star: the start system's zones in play again (each still parked till you go to it)
        else Worlds.Restore(here);
        Charts.Visited.Add(here.Star);
        return home ? "parked" : here == Worlds.Home ? "in play again" : Worlds.Systems.Contains(left) ? "kept, a sleeper on it" : "freed";
    }

    /// <summary>The seed the system's frame stands against the galaxy by (<see cref="SkyFrame.Tilt"/>): the start world's at home, the star's own elsewhere.</summary>
    public ulong FrameSeed(int star) => Stars.Galaxy.SystemSeed(star);

    // ---- The system left ---------------------------------------------------------------------

    /// <summary>Into the tunnel this long, s, its cover is all but whole: what is drawn from then on goes unseen.</summary>
    const double CoverFrom = 0.75;

    /// <summary>Every zone of the start system out of play: as a world's surface waits under its orbit, its orbits and moons too.</summary>
    void ParkHome()
    {
        Worlds.HomeParked = true;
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
            z.Visible = false; // (its world parked by its points: nobody is on it)
            if (z is not OrbitZone) WorldManager.Mute(z); // a surface's sky and light off (an orbit's are its space sky's, off above)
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
        foreach (OrbitZone o in Worlds.Orbits)
        {
            yield return o;
            foreach (Celestial c in o.Bodies)
                if (c.Surface != null && c.Surface != Game.Surface) yield return c.Surface;
        }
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
}
