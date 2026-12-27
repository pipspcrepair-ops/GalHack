using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PlanetSurface.Poi;
using ShipHandling.Handling;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Places;

/// <summary>What a sky ship is doing.</summary>
public enum SkyPhase { Landed, Rising, Cruising, Circling, Approaching, Descending, Fleeing, Wrecked }

/// <summary>
/// One generated vessel going about its business in the sky, flown by its pilot through the stick (<see cref="SkyPilot"/>):
/// up off the ground, across to its next place at a height over whatever lies ahead, round the place if it's a scout's
/// look, down onto a clear spot beside it, a while there, then on. Hit, it runs; it never fires. Shot down, it is a wreck
/// like any other. Far from the sleeper the same flight goes on: only a landing where the ground has no collision yet is
/// set down on the ground's own height, as a hull out of the collision's reach is.
/// </summary>
public sealed class Skyship
{
    public readonly Vessel Vessel;
    public readonly CraftRole Role;
    public SkyPhase Phase { get; private set; } = SkyPhase.Cruising;

    /// <summary>The place it is at, or was last (null till it has been to one), and the one it is bound for.</summary>
    public PoiSite At { get; private set; }
    public PoiSite Bound { get; private set; }

    /// <summary>Where it means to put down (frame metres, where its origin comes to rest), or to circle round.</summary>
    public N.Vector3 Spot => _down.At;

    /// <summary>The same with the heading it will stand on, and the most its search found left under one of its feet there.</summary>
    public SkyTraffic.LandingSpot Down => _down;
    SkyTraffic.LandingSpot _down;

    /// <summary>Plants its landings have felled (tests).</summary>
    public int Felled { get; private set; }

    /// <summary>What still grows in its way down, the next it meets last (<see cref="SkyTraffic.InTheWay"/>); null where nothing does.</summary>
    List<(long Plant, N.Vector3 Root, float Meets)> _way;
    Task<List<(long Plant, N.Vector3 Root, float Top)>> _asked;

    /// <summary>Tests: places it has left, landings made, the least height over the ground in cruise, hits taken from collisions (not shots) in flight.</summary>
    public int Departures { get; private set; }
    public int Landings { get; private set; }
    public float LeastClearance { get; private set; } = float.PositiveInfinity;
    public int Bumps { get; private set; }
    public int Flights => Departures;
    /// <summary>Tests: how many times it has fled, and the places it has landed at.</summary>
    public int Fled { get; private set; }
    public readonly System.Collections.Generic.List<PoiSite> Visited = new();

    /// <summary>The share of the usual wait at a stop (tests shorten it).</summary>
    public static float WaitScale = 1f;

    readonly SkyTraffic _traffic;
    readonly Rng _rng;
    float _wait, _altitude, _altitudeIn, _circled = -1f, _fleeFor;
    /// <summary>Lifting out of a place, the height over its roofs it goes straight up to.</summary>
    float _over = float.NegativeInfinity;
    int _struck, _bumps, _leg, _retries, _waited;
    bool _leaving;

    /// <summary>The spots by the place it is bound for that it was turned away from.</summary>
    readonly List<N.Vector3> _refused = new();

    /// <summary>Tests: ticks it has held over somebody under it, the longest over one spot, and spots it gave up.</summary>
    public int Waited { get; private set; }
    public int LongestWait { get; private set; }
    public int TurnedAway { get; private set; }
    float _heading;

    /// <summary>A ship in the air on its way to put down by a place, on a spot found for it there.</summary>
    public Skyship(SkyTraffic traffic, Vessel vessel, CraftRole role, PoiSite to, SkyTraffic.LandingSpot down, ulong seed)
    {
        _traffic = traffic;
        Vessel = vessel;
        Role = role;
        Bound = to;
        Aim(down);
        _rng = new Rng(seed);
        _heading = MathX.Heading(vessel.Body.InParentRotation);
        vessel.Body.InParentVelocity = MathX.Forward(vessel.Body.InParentRotation) * Cruise;
    }

    float Cruise => MathF.Min((Vessel.Stats?.TopSpeed ?? 40f) * 0.7f, Role == CraftRole.Scout ? 46f : 36f);
    float Clearance => Over(_traffic, ClearanceOf(Role));
    static float ClearanceOf(CraftRole role) => role == CraftRole.Scout ? 65f : 80f;

    /// <summary>A height over the ground, m, or over the tallest tree that may stand there if that is more.</summary>
    static float Over(SkyTraffic traffic, float height) => MathF.Max(height, traffic.Growth + 12f);

    /// <summary>The height it would cruise at from here, going this way.</summary>
    public static float Height(SkyTraffic traffic, N.Vector3 from, N.Vector3 dir, CraftRole role) =>
        MathF.Min(traffic.HighestAhead(from, dir, 450f) + Over(traffic, ClearanceOf(role)), SkyTraffic.Ceiling);
    float Wait() => (Role == CraftRole.Scout ? 25f : 45f) * (1f + _rng.Float()) * WaitScale;

    /// <summary>Landed, it stays at least this much longer (tests and shots).</summary>
    public void Stay(float seconds) => _wait = MathF.Max(_wait, seconds);

    /// <summary>Its ship went round the map: so does where it is bound.</summary>
    public void Shift(Vector3 by)
    {
        _down = _down with { At = _down.At + by.ToNumerics() };
        for (int i = 0; i < _refused.Count; i++) _refused[i] += by.ToNumerics();
    }

    public void Tick(float dt)
    {
        Vessel v = Vessel;
        if (Phase == SkyPhase.Wrecked) return;
        if (v.IsWreck || v.Flight == null || v.Body.Kind != BodyKind.Vessel || v.Structure.Core == null)
        {
            Phase = SkyPhase.Wrecked;
            v.Roles.Stood(SkyTraffic.PilotName);
            return;
        }
        if (v.Roles.Pilot != SkyTraffic.PilotName)
        {
            if (v.Flight.Input.Seated) v.Flight.Input = PilotInput.Autopilot; // its pilot's seat was taken from them: nobody flies it
            return;
        }
        // Shot at or caught in a blast: it runs. Knocks against anything else in flight are counted (tests).
        if (v.Hits.ShotsTaken > _struck)
        {
            _struck = v.Hits.ShotsTaken;
            if (Phase != SkyPhase.Fleeing) Flee();
        }
        int bumps = v.Hits.HitsTaken - v.Hits.ShotsTaken;
        if (bumps > _bumps && Phase is SkyPhase.Cruising or SkyPhase.Circling or SkyPhase.Approaching) Bumps += bumps - _bumps;
        _bumps = bumps;
        float above = v.AboveGround;
        if (Phase is SkyPhase.Cruising or SkyPhase.Circling) LeastClearance = MathF.Min(LeastClearance, above);
        switch (Phase)
        {
            case SkyPhase.Landed:
                v.Flight.Input = PilotInput.LetGo;
                if ((_wait -= dt) > 0f) return;
                Depart();
                return;
            case SkyPhase.Rising:
                Steer(N.Vector3.UnitY * 5f, _heading);
                if (above > Over(_traffic, 22f)) Phase = SkyPhase.Cruising;
                return;
            case SkyPhase.Cruising:
                CruiseTo(dt, above);
                return;
            case SkyPhase.Circling:
                Circle(dt);
                return;
            case SkyPhase.Approaching:
                Approach(dt);
                return;
            case SkyPhase.Descending:
                Descend();
                return;
            case SkyPhase.Fleeing:
                Run(dt);
                return;
        }
    }

    // ---- Legs ---------------------------------------------------------------------------------------------

    /// <summary>The look for a spot to put down, worked a little each tick until it is done.</summary>
    SkyTraffic.SpotSearch _search;

    /// <summary>Off to the next place: a scout's look round it starts at once; a landing waits for its spot to be found.</summary>
    void Depart()
    {
        if (_search == null)
        {
            bool lands = Role == CraftRole.Trader || _leg % 3 == 2;
            PoiSite next = _traffic.NextStop(this, lands);
            if (next == null) { _wait = 10f; return; }
            if (!lands)
            {
                Begin(next, null);
                return;
            }
            _search = _traffic.FindSpot(next, Vessel);
        }
        if (!_traffic.Advance(_search)) return;
        SkyTraffic.SpotSearch q = _search;
        _search = null;
        if (q.Spot == null) { _wait = 10f; return; }
        Begin(q.Site, q.Spot);
    }

    /// <summary>Tests: off at once to put down on a given spot by a place.</summary>
    public void Bring(PoiSite to, SkyTraffic.LandingSpot down)
    {
        _search = null;
        Begin(to, down);
    }

    /// <summary>Off to a place: to put down on a spot found there, or with none, for a look round it.</summary>
    void Begin(PoiSite to, SkyTraffic.LandingSpot? down)
    {
        Bound = to;
        Aim(down ?? new(_traffic.CentreOf(to, Vessel.Body.InParentPosition), 0f));
        _leg++;
        (_retries, _leaving) = (0, false);
        _refused.Clear();
        Departures++;
        if (Phase is SkyPhase.Landed) Phase = SkyPhase.Rising;
        else Phase = SkyPhase.Cruising;
        _altitudeIn = 0f;
        _circled = down != null ? -1f : 0f;
    }

    void Aim(in SkyTraffic.LandingSpot down)
    {
        // (Its search takes a while: the frame may have gone round the map meanwhile.)
        _down = down with { At = _traffic.Zone.Planet.NearestCopy(down.At.ToGodot(), Vessel.Body.InParentPosition.ToGodot()).ToNumerics() };
        _way = null;
        _waited = 0;
        _asked = down.Wooded ? _traffic.InTheWayLater(Vessel, _down) : null;
    }

    /// <summary>Across to the next place at a height over whatever lies ahead, slowing as it nears it.</summary>
    void CruiseTo(float dt, float above)
    {
        N.Vector3 p = Vessel.Body.InParentPosition;
        N.Vector3 to = MathX.Flat(Spot - p);
        float d = to.Length();
        if (_circled >= 0f && d < CircleRadius + 30f) { Phase = SkyPhase.Circling; return; }
        if (_circled < 0f && d < 320f) { Phase = SkyPhase.Approaching; return; }
        N.Vector3 dir = d > 1e-3f ? to / d : MathX.Forward(Vessel.Body.InParentRotation);
        float speed = MathF.Min(Cruise, d * 0.1f + 6f);
        Hold(dir, speed, MathF.Min(d, MathF.Max(450f, speed * 14f)), Clearance, dt, boost: false);
    }

    const float CircleRadius = 160f;

    /// <summary>A scout's look round a place: once round it at a lower height, then on.</summary>
    void Circle(float dt)
    {
        N.Vector3 p = Vessel.Body.InParentPosition, out_ = MathX.Flat(p - Spot);
        float r = MathF.Max(out_.Length(), 1f);
        N.Vector3 radial = out_ / r, tangent = new(-radial.Z, 0f, radial.X);
        float speed = MathF.Min(Cruise, 30f);
        N.Vector3 dir = N.Vector3.Normalize(tangent * speed + radial * Math.Clamp(CircleRadius - r, -20f, 20f));
        _circled += speed / CircleRadius * dt;
        Hold(dir, speed, 260f, Over(_traffic, Clearance * 0.8f), dt, boost: false);
        if (_circled < MathF.Tau) return;
        Arrive(landed: false);
        Depart();
    }

    void Approach(float dt)
    {
        N.Vector3 p = Vessel.Body.InParentPosition, to = MathX.Flat(Spot - p);
        float d = to.Length();
        N.Vector3 dir = d > 1e-3f ? to / d : N.Vector3.Zero;
        float speed = Math.Clamp(d * 0.12f, 0f, Cruise);
        // Near it, it turns to the heading it will stand on: its feet were measured on the ground that way round.
        _heading = d > TurnsAt ? SkyPilot.HeadingOf(dir) : _down.Heading;
        // Down to a hover over the spot, held over the ground still between.
        if ((_altitudeIn -= dt) <= 0f)
        {
            _altitudeIn = 0.5f;
            _altitude = MathF.Max(Spot.Y + 30f, _traffic.HighestAhead(p, dir, d) + Over(_traffic, 25f));
        }
        Steer(dir * speed + N.Vector3.UnitY * Vertical(_altitude, p.Y), _heading);
        float flat = MathX.Flat(Vessel.Body.InParentVelocity).Length();
        if (_leaving)
        {
            Depart();
            return;
        }
        if (_search != null)
        {
            // Holding over it while another spot is found; with no other by the place, it goes on to the next.
            if (!_traffic.Advance(_search)) return;
            if (_search.Spot is { } again) Aim(again);
            else GiveUp();
            _search = null;
            return;
        }
        if (d < 6f && flat < 2.5f && MathF.Abs(MathX.WrapAngle(MathX.Heading(Vessel.Body.InParentRotation) - _down.Heading)) < Turned)
        {
            // The spot is checked again now it can be seen: a hull there, and another is found; somebody under it, and it holds till they are out of its way.
            if (!_traffic.Clear(_down, Vessel))
            {
                Refused();
                return;
            }
            if (Waits()) return;
            Phase = SkyPhase.Descending;
            _way = _asked == null ? null : _traffic.InTheWay(Vessel, _asked);
        }
    }

    /// <summary>
    /// Whether it holds where it is for somebody under it, who has <see cref="WaitsFor"/> ticks over each spot to get out of its way (the owner, 24 Dec: they should make
    /// way): after that it looks for another, so it comes down on nobody and hangs over nobody for good.
    /// </summary>
    bool Waits()
    {
        if (!_traffic.SomeoneUnder(_down, Vessel)) return false;
        Waited++;
        LongestWait = Math.Max(LongestWait, ++_waited);
        if (_waited >= WaitsFor) Refused();
        return true;
    }

    /// <summary>Ticks it holds over somebody before it goes elsewhere: 15 s, a walk out from under the widest of them and time to see it.</summary>
    public const int WaitsFor = 900;

    /// <summary>Its spot is taken after all: it holds over it while another by the place is found, <see cref="Tries"/> times, and then goes on to the next place.</summary>
    void Refused()
    {
        TurnedAway++;
        Phase = SkyPhase.Approaching;
        _altitudeIn = 0f;
        _refused.Add(Spot);
        if (_retries++ < Tries) _search = _traffic.FindSpot(Bound, Vessel, _refused);
        else GiveUp();
    }

    void GiveUp()
    {
        Arrive(landed: false);
        _leaving = true;
    }

    /// <summary>Other spots it looks for by a place where the one it came to was taken.</summary>
    const int Tries = 3;

    /// <summary>Where its pilot slows below 2 m/s on the way down, m over where it comes to rest: a hull slower than that shoves nobody aside, so from here down it looks under itself again.</summary>
    const float LooksAgain = 2f / SkyPilot.Eases;

    /// <summary>How near over its spot it is past turning back, m.</summary>
    const float Committed = 1.5f;

    /// <summary>How near its spot it turns to its landing's heading, m, and how near that heading it must be to come down, radians.</summary>
    const float TurnsAt = 12f, Turned = 0.04f;

    /// <summary>
    /// Down onto its spot, by the height its search found it to stand at there (<see cref="Spot"/>): no column of the
    /// ground is walked on a tick (that walk, every tick of a descent, was its main-thread spikes).
    /// </summary>
    void Descend()
    {
        Vessel v = Vessel;
        float height = v.Body.InParentPosition.Y - Spot.Y;
        if (height is < LooksAgain and > Committed && Waits())
        {
            Steer(MathX.LimitLength(MathX.Flat(Spot - v.Body.InParentPosition) * 0.6f, 2f) + N.Vector3.UnitY * Math.Clamp((LooksAgain - height) * SkyPilot.Eases, 0f, 1f), _heading);
            return;
        }
        Fell(height);
        if (v.Controller is { Frozen: true })
        {
            Arrive(landed: true);
            return;
        }
        if (height < 0.4f && !(_down.Deck is { } deck ? v.Controller.GroundDistance < v.Body.InParentPosition.Y - deck + 0.5f : _traffic.Collides(v.Body.InParentPosition)))
        {
            // No collision under it yet (out of the sleeper's reach), its ground's or its bridge's: set down as it stands there.
            v.Controller.PlaceLanded(v.Body, Spot, _heading);
            v.Binding.Teleport();
            Arrive(landed: true);
            return;
        }
        v.Flight.Input = SkyPilot.Land(v, new N.Vector2(Spot.X, Spot.Z), height, _heading);
    }

    /// <summary>
    /// Fells the trees it is about to come down on (the owner, 24 Dec: only where no spot is clear), as PLACE does those under a craft it sets down, each only as
    /// it gets to it: turned away or shot down over them, it has felled none.
    /// </summary>
    void Fell(float height)
    {
        if (_way == null) return;
        int left = _way.Count;
        while (left > 0 && _way[left - 1].Meets > height - FellsAhead) left--;
        if (left == _way.Count) return;
        Felled += _way.Count - left;
        _traffic.Zone.Uproot(_way.Skip(left).Select(t => (t.Plant, _traffic.Zone.Planet.NearestCopy(t.Root.ToGodot(), Spot.ToGodot()).ToNumerics())));
        _way.RemoveRange(left, _way.Count - left);
    }

    /// <summary>How far over a tree's top it fells it, m.</summary>
    const float FellsAhead = 1f;

    void Arrive(bool landed)
    {
        At = Bound;
        if (!landed) return;
        Landings++;
        _over = _down.InPlace ? _traffic.HighestAhead(Spot, N.Vector3.UnitX, 0f) : float.NegativeInfinity;
        Visited.Add(At);
        Phase = SkyPhase.Landed;
        _wait = Wait();
        Vessel.Flight.Input = PilotInput.LetGo;
        _traffic.Landed(this);
    }

    // ---- Running ------------------------------------------------------------------------------------------

    void Flee()
    {
        Phase = SkyPhase.Fleeing;
        _search = null;
        _leaving = false;
        Fled++;
        _fleeFor = 25f;
    }

    /// <summary>Away from the sleeper flat out, climbing, on the boost when it's ready; then on to a place away from them.</summary>
    void Run(float dt)
    {
        N.Vector3 p = Vessel.Body.InParentPosition, away = MathX.Flat(p - _traffic.Threat(p));
        N.Vector3 dir = away.LengthSquared() > 1f ? N.Vector3.Normalize(away) : MathX.Forward(Vessel.Body.InParentRotation);
        float top = Vessel.Stats?.TopSpeed ?? 50f;
        Hold(dir, top, 500f, Clearance + 120f, dt, boost: true);
        if ((_fleeFor -= dt) > 0f) return;
        // On to a place away from the sleeper, still running while its spot is found; with none, a look round it instead.
        if (_search == null)
        {
            PoiSite next = _traffic.NextStop(this, lands: true, awayFromThreat: true);
            if (next == null) { _fleeFor = 5f; return; }
            _search = _traffic.FindSpot(next, Vessel);
        }
        if (!_traffic.Advance(_search)) return;
        SkyTraffic.SpotSearch q = _search;
        _search = null;
        Begin(q.Site, q.Spot);
    }

    // ---- Flying ------------------------------------------------------------------------------------------------

    /// <summary>On a flat heading at a speed, at a height over the ground ahead (sampled every half second): it climbs before it goes fast.</summary>
    void Hold(N.Vector3 dir, float speed, float ahead, float clearance, float dt, bool boost)
    {
        N.Vector3 p = Vessel.Body.InParentPosition;
        if ((_altitudeIn -= dt) <= 0f)
        {
            _altitudeIn = 0.5f;
            _altitude = MathF.Min(_traffic.HighestAhead(p, dir, ahead) + clearance, SkyTraffic.Ceiling);
        }
        float short_ = _altitude - p.Y;
        if (p.Y >= _over) _over = float.NegativeInfinity; // (clear of the place it stood in: over lower land it may cruise under that height)
        float hold = p.Y < _over ? 0f : Math.Clamp(1f - (short_ - 25f) / 80f, 0.2f, 1f);
        _heading = SkyPilot.HeadingOf(dir);
        Steer(dir * speed * hold + N.Vector3.UnitY * Vertical(_altitude, p.Y), _heading, boost);
    }

    static float Vertical(float want, float y) => Math.Clamp((want - y) * 0.35f, -5f, 8f);

    void Steer(N.Vector3 velocity, float heading, bool boost = false) =>
        Vessel.Flight.Input = SkyPilot.Velocity(Vessel, velocity, heading, boost);
}
