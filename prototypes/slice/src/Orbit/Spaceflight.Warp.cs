using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PlanetSurface.Skies;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using Slice.Worlds;
using N = System.Numerics;

namespace Slice.Orbit;

/// <summary>The warp drive's trips (data/warp.json).</summary>
public sealed class WarpRules
{
    public double TripSecondsPerAu { get; set; } = 6;
    public double LeastTripSeconds { get; set; } = 2;
    public float ShortRangeSpeed { get; set; } = 30;
    public float Inside { get; set; } = 300;
    public double HighOrbitAcross { get; set; } = 45;
    public float Clearance { get; set; } = 1500;
    public float WreckClearance { get; set; } = 450;
    public float WreckStandOff { get; set; } = 350;
    public double PointedWithin { get; set; } = 5;
    public float StillUnder { get; set; } = 0.5f;
    public string[] Flown { get; set; } = System.Array.Empty<string>();

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    };

    static WarpRules _shared;
    public static WarpRules Shared => _shared ??= JsonSerializer.Deserialize<WarpRules>(File.ReadAllText(GameData.Own("data/warp.json")), Json)
        ?? throw new InvalidDataException("empty warp.json");
}

/// <summary>
/// A warp's route as the console shows it: to what, short-range (free, in the orbit you are in) or not, its chart AU, the
/// warp cells it burns, its seconds (spool and trip), and what stops it (null: nothing).
/// </summary>
public sealed record WarpRoute(Orbiter Body, Vessel Wreck, string Name, bool Short, double Au, int Cells, double SpoolSeconds, double TripSeconds, string Refusal, Vessel Carrier)
{
    public double Seconds => SpoolSeconds + TripSeconds;
}

/// <summary>
/// The warp drive (DESIGN.md travel, solar-systems.md section 8): any Flight structure carrying a powered warp drive, with
/// warp cells in its core storage and its shield down, jumps to any world, moon, giant, star or belt of the system, about a
/// cell a chart AU, and arrives at rest in the destination's highest orbit (a giant's and the star's high orbit), clear of
/// bodies and wrecks, facing it, the sky as the pilot left it. A body or wreck of the orbit you are in is a short-range warp:
/// free, from 30 m/s. One <see cref="Jump"/> carries it, shared with the fold drive.
/// </summary>
public partial class Spaceflight
{
    public const string WarpDrive = "warp-drive";

    public WarpRules Warping = WarpRules.Shared;

    /// <summary>The structure the jump key's warp carries: the Flight structure you pilot, or null. A holo-table gives its own structure.</summary>
    public Vessel WarpCarrier => Game.Local?.Body.Seated is { Flight: not null, IsDerelict: false } v ? v : null;

    /// <summary>Where you are in the system's frame: your eye in orbit, else the body you are on.</summary>
    public D3 HereInSystem()
    {
        StarSystem model = SystemHere;
        if (Game.InOrbit) return ToSystem(Orbit, Game.Camera.GlobalPosition.ToNumerics());
        return model.Position(Game.Local.Body.Zone.Body ?? model.Home, Game.DaysIn(model));
    }

    /// <summary>A warp's route to a body of the system from where you are now, carried by <paramref name="carrier"/> (the pilot's structure if none is given).</summary>
    public WarpRoute Route(Orbiter body, Vessel carrier = null) => Route(body, null, carrier ?? WarpCarrier);

    /// <summary>A short-range warp's route to a wreck of the orbit you are in.</summary>
    public WarpRoute Route(Vessel wreck) => Route(null, wreck, WarpCarrier);

    WarpRoute Route(Orbiter body, Vessel wreck, Vessel v)
    {
        StarSystem model = SystemHere;
        double days = Game.DaysIn(model);
        bool inOrbit = Game.InOrbit;
        bool isShort = wreck != null || inOrbit && WorldManager.Circling(body) == WorldManager.Circling(Orbit.Home.Body); // a body of the world or giant you are round, whichever orbit world it is in
        D3 at = wreck != null ? ToSystem(Orbit, wreck.Body.InParentPosition) : model.Position(body, days);
        double au = (at - HereInSystem()).Length / StarSystem.AuMetres;
        DriveFuel fuel = v?.Power.Rules.Drives.GetValueOrDefault(WarpDrive);
        double per = fuel?.Per ?? 1, spool = fuel?.Spool ?? 6;
        int cells = isShort ? 0 : (int)Math.Ceiling(au * per - 1e-9);
        double trip = Math.Max(Warping.LeastTripSeconds, isShort ? 0 : au * Warping.TripSecondsPerAu);
        string name = wreck != null ? wreck.Name : Charts.Tidy(body.Name);
        return new WarpRoute(body, wreck, name, isShort, au, cells, spool, trip, Refusal(v, body, wreck, isShort, isShort ? 0 : au), v);
    }

    /// <summary>What stops a warp now, as the console shows it, or null.</summary>
    string Refusal(Vessel v, Orbiter body, Vessel wreck, bool isShort, double au)
    {
        if (Jumping?.Running == true) return Jumping.Holding ? "IN WARP" : "SPOOLING";
        if (v == null) return "NOT PILOTING";
        if (v.Power.Missing(WarpDrive) is string missing) return missing;
        if (v.Structure.Mode != CoreMode.Flight) return "NOT IN FLIGHT";
        if (!Game.InOrbit || Band < 1f) return "NOT IN SPACE";
        if (wreck == null && Here.Body == body && v.Body.InParentPosition.ToGodot().DistanceTo(Here.Centre) < HighOrbit(Orbit, Here) + 500f) return "HERE";
        if (isShort && v.Body.InParentVelocity.Length() < Warping.ShortRangeSpeed) return $"UNDER {Warping.ShortRangeSpeed:F0} M/S";
        if (v.Power.ShieldUp) return "SHIELDS UP";
        return v.Power.JumpFault(WarpDrive, au);
    }

    /// <summary>What the last <see cref="WarpHold"/> measured, for the log when a wind-up stops.</summary>
    public string HoldSeen { get; private set; }

    /// <summary>
    /// What a warp's wind-up asks of its craft now (owner, 21 Dec): pointed at the body it goes to, nose within
    /// <see cref="WarpRules.PointedWithin"/> degrees; and held still, unless its best warp drive is one flown through its wind-up
    /// (<see cref="WarpRules.Flown"/>). NOT POINTED or NOT STILL, or null. The pointing is judged in the zone's own frame, where the
    /// pilot steers. An orbit's frame turns with its world's day (<see cref="WorldToSystem"/>), so the whole sky wheels round a craft at
    /// rest there, about 0.6° a second round a fast-turning giant: through the wind-up the nose is held against where its target stood as
    /// the wind-up began (<paramref name="heldOn"/>, the zone's frame), so the pilot's own turn spoils it and the sky's never does.
    /// </summary>
    public string WarpHold(Vessel v, Orbiter body, N.Vector3? heldOn = null)
    {
        N.Vector3 to = heldOn ?? TargetIn(v, body);
        N.Vector3 nose = N.Vector3.Normalize(N.Vector3.Transform((v.PilotBasis * Vector3.Forward).ToNumerics(), v.Body.InParentRotation));
        double cos = to == N.Vector3.Zero ? -1 : N.Vector3.Dot(nose, to);
        HoldSeen = $"the nose {Math.Acos(Math.Clamp(cos, -1, 1)) * 180 / Math.PI:F1}° off {body.Name}{(heldOn != null ? " as it stood when the wind-up began" : "")}, {v.Body.InParentVelocity.Length():F2} m/s";
        if (cos < Math.Cos(Warping.PointedWithin * Math.PI / 180)) return "NOT POINTED";
        if (!Warping.Flown.Any(v.Power.Fitted) && v.Body.InParentVelocity.Length() > Warping.StillUnder) return "NOT STILL";
        return null;
    }

    /// <summary>The way from a craft to a body now, in the zone's world frame: a unit vector, or zero when the craft is at the body.</summary>
    N.Vector3 TargetIn(Vessel v, Orbiter body)
    {
        StarSystem model = SystemHere;
        D3 to = model.Position(body, Game.DaysIn(model)) - ToSystem(Orbit, v.Body.InParentPosition);
        if (to.Length < 1) return N.Vector3.Zero;
        var along = new N.Vector3((float)(to.X / to.Length), (float)(to.Y / to.Length), (float)(to.Z / to.Length));
        return N.Vector3.Normalize(N.Vector3.Transform(along, N.Quaternion.Conjugate(WorldToSystem(Orbit))));
    }

    /// <summary>Starts a warp to a body of the system, carried by <paramref name="carrier"/> (the pilot's if none). Null once it spools; else what stops it.</summary>
    public string Warp(Orbiter body, Vessel carrier = null) => Warp(Route(body, carrier));

    /// <summary>Starts a short-range warp to a wreck of the orbit you are in.</summary>
    public string Warp(Vessel wreck) => Warp(Route(wreck));

    string Warp(WarpRoute r)
    {
        if (r.Refusal != null) return r.Refusal;
        // The route is clear; what the pilot does is asked as it starts and all through the wind-up (WarpTo.Holds).
        if (!r.Short && WarpHold(r.Carrier, r.Body) is string hold) return hold;
        return StartJump(r.Carrier, WarpDrive, r.Short ? 0 : r.Au, r.TripSeconds, new WarpTo(this, r, HereInSystem()));
    }

    /// <summary>
    /// The radius of a body's highest orbit, from its centre (m): for a world, just inside the edge of the space where it is
    /// the body below (its crossing, the band, and as far again as a moon's reach goes past it); for a giant or the star,
    /// <see cref="HighOrbitOf"/>; a belt's frame is a point in it.
    /// </summary>
    public float HighOrbit(OrbitZone o, Celestial c)
    {
        if (o.HasGlobe || !c.IsOrbitBody)
            return c.RadiusFor(c.Ceiling + Rules.Crossing.Band) + Rules.Space.ReachPast - Warping.Inside;
        return c.Body.Kind is OrbiterKind.GasGiant or OrbiterKind.Star ? HighOrbitOf(c.Body, Warping) : 0f;
    }

    /// <summary>
    /// A giant's or the star's highest orbit, from its centre (m): as far out as it spans <see cref="WarpRules.HighOrbitAcross"/>
    /// degrees across (it fills the view), and clear of its rings. No star's is nearer than a yellow dwarf's: round a compact
    /// star (a white dwarf, a neutron star, a black hole) you arrive and stop where you would round any star, until F1 draws them.
    /// </summary>
    public static float HighOrbitOf(Orbiter body, WarpRules rules)
    {
        double size = body.Kind == OrbiterKind.Star ? Math.Max(body.Radius, StarSystem.StarRadius(GalHack.Stars.StarKind.YellowDwarf)) : body.Radius;
        double r = size / Math.Sin(rules.HighOrbitAcross * Math.PI / 360.0);
        if (body.Ring is { } ring) r = Math.Max(r, body.Radius * ring.Outer * 1.05);
        return (float)r;
    }

    /// <summary>The orbit a warp left, parked by its points as it was, hidden (its environment and sun off), to come back to.</summary>
    void LeaveOrbit(SurfaceZone from)
    {
        if (from is OrbitZone o)
        {
            o.Space.Show(false, 0f);
            o.Space.Light(0f);
            foreach (Celestial c in o.Bodies)
                if (c.Globe != null) c.Globe.Visible = false; // its globes hang outside the zone (the far land from its surfaces): none stays in another orbit's view
        }
        from.Visible = false;
    }

    /// <summary>A warp's destination: the orbit holding the body (its one making waited on, if it is still being made) and the point in its highest orbit.</summary>
    sealed class WarpTo : IJumpDestination
    {
        readonly Spaceflight _f;
        WarpRoute _route;
        readonly D3 _from;
        OrbitZone _zone;
        Making _making;
        bool _made;

        public WarpTo(Spaceflight flight, WarpRoute route, D3 from)
        {
            _f = flight;
            _route = route;
            _from = from;
        }

        public string Name => _route.Name;

        /// <summary>The orbit it arrives in (once known).</summary>
        public OrbitZone Zone => _zone ?? _making?.Orbit;
        SurfaceZone IJumpDestination.Zone => Zone;

        /// <summary>A warp's wind-up holds while its craft stays pointed (and still, at T1); a short-range one has no such rule.</summary>
        /// <summary>Where its target stood in the zone's frame as the wind-up began: the nose is held on that (<see cref="WarpHold"/>).</summary>
        N.Vector3? _heldOn;

        public string Holds(Spaceflight flight, Vessel carrier)
        {
            if (_route.Short || carrier == null) return null;
            _heldOn ??= flight.TargetIn(carrier, _route.Body);
            return flight.WarpHold(carrier, _route.Body, _heldOn);
        }

        public void Begin(Spaceflight flight)
        {
            if (_route.Wreck != null)
            {
                _zone = (OrbitZone)_route.Wreck.Zone;
                return;
            }
            _making = flight.Worlds.Make(_route.Body, out _made); // the one making of its world, whoever started it (none once it is made)
            if (_making == null) Found(flight.Worlds.OrbitOf(_route.Body));
        }

        /// <summary>The orbit holding the body: a moon's surface starts being made now, so it is there when you come down.</summary>
        void Found(OrbitZone zone)
        {
            _zone = zone;
            if (WorldManager.CelestialOf(zone, _route.Body)?.Surface is { Making: false } s) s.Make();
        }

        public bool Step(Spaceflight flight)
        {
            if (_zone == null)
            {
                if (!_making.Step()) return false;
                Found(_making.Orbit);
            }
            return _zone.Ready;
        }

        public JumpArrival Arrival(Spaceflight flight, Vessel carrier)
        {
            OrbitZone o = _zone;
            o.Move(); // its bodies where the clock has them now
            StarSystem model = o.Home.Seen;
            double days = o.Days;
            Celestial c = _route.Wreck != null ? null : WorldManager.CelestialOf(o, _route.Body);
            N.Vector3 centre = _route.Wreck != null ? _route.Wreck.Body.InParentPosition : c?.Centre.ToNumerics() ?? FromSystem(o, model.Position(_route.Body, days));
            float radius = _route.Wreck != null ? flight.Warping.WreckStandOff : flight.HighOrbit(o, c);
            N.Quaternion toWorld = N.Quaternion.Conjugate(WorldToSystem(o));
            D3 back = _from - ToSystem(o, centre);
            // On the side it came from; round a body whose zone is centred off it (a giant's, the star's), at the zone's centre.
            N.Vector3 away = c == o.Home && o.Home.Shift != N.Vector3.Zero ? Toward(o)
                : back.Length > 1 ? N.Vector3.Normalize(N.Vector3.Transform(new N.Vector3((float)back.X, (float)back.Y, (float)back.Z), toWorld)) : N.Vector3.UnitY;
            N.Vector3 at = flight.ClearOf(o, centre, away, radius, c);
            // The structure keeps its turn in the system's frame (the sky as it was), turned the least way for its pilot to face what it went to.
            N.Quaternion turn = N.Quaternion.Normalize(toWorld * WorldToSystem(flight.Orbit) * carrier.Body.InParentRotation);
            N.Vector3 nose = N.Vector3.Transform((carrier.PilotBasis * Vector3.Forward).ToNumerics(), turn), want = N.Vector3.Normalize(centre - at);
            if (radius < 1f) want = N.Vector3.Normalize(-away);
            turn = N.Quaternion.Normalize(Between(nose, want) * turn);
            return new JumpArrival(o, at, turn);
        }

        public void Left(Spaceflight flight, SurfaceZone from)
        {
            if (from != null) flight.LeaveOrbit(from);
            LetGo();
        }

        public void Dropped(Spaceflight flight)
        {
            if (_made) flight.Worlds.Unmake(_making); // started for this warp: it goes with it (the next jump there starts it again)
            LetGo();
        }

        /// <summary>Done with: the jump's record keeps its name and no hold on a zone, a wreck or the system's model.</summary>
        void LetGo()
        {
            (_zone, _making) = (null, null);
            _route = _route with { Body = null, Wreck = null };
        }
    }

    /// <summary>From a zone's own body toward its fixed centre: the side of it the zone was made on (straight up when it is centred on it).</summary>
    internal static N.Vector3 Toward(OrbitZone o) => o.Home.Shift == N.Vector3.Zero ? N.Vector3.UnitY : N.Vector3.Normalize(-o.Home.Shift);

    /// <summary>The least turn taking one direction to another.</summary>
    static N.Quaternion Between(N.Vector3 from, N.Vector3 to)
    {
        float d = N.Vector3.Dot(from, to);
        if (d > 0.99999f) return N.Quaternion.Identity;
        N.Vector3 axis = N.Vector3.Cross(from, to);
        if (axis.LengthSquared() < 1e-8f) axis = MathF.Abs(from.X) < 0.9f ? N.Vector3.Cross(from, N.Vector3.UnitX) : N.Vector3.Cross(from, N.Vector3.UnitY);
        return N.Quaternion.CreateFromAxisAngle(N.Vector3.Normalize(axis), MathF.Acos(Math.Clamp(d, -1f, 1f)));
    }

    /// <summary>
    /// The arrival point round <paramref name="centre"/> at <paramref name="radius"/>: on the side it was come from, or the
    /// nearest way round from there that is clear of every other body's air and of wrecks, with a clear line to the centre.
    /// </summary>
    N.Vector3 ClearOf(OrbitZone o, N.Vector3 centre, N.Vector3 away, float radius, Celestial self)
    {
        N.Vector3 side = N.Vector3.Normalize(MathF.Abs(away.Y) < 0.9f ? N.Vector3.Cross(away, N.Vector3.UnitY) : N.Vector3.Cross(away, N.Vector3.UnitX));
        for (int k = 0; k < 97; k++)
        {
            N.Vector3 d = away;
            if (k > 0)
            {
                float tilt = MathF.PI / 12f * ((k + 7) / 8), round = k * 2.39996f; // rings of 8, 15 degrees apart, a golden angle round
                N.Quaternion q = N.Quaternion.CreateFromAxisAngle(away, round) * N.Quaternion.CreateFromAxisAngle(side, tilt);
                d = N.Vector3.Transform(away, q);
            }
            N.Vector3 p = centre + d * radius;
            if (Clear(o, p, centre, self)) return p;
        }
        return centre + away * radius;
    }

    bool Clear(OrbitZone o, N.Vector3 p, N.Vector3 centre, Celestial self)
    {
        if (p.Length() > Rules.Space.ZoneRadius - Warping.Clearance) return false; // inside the zone, round its fixed centre
        foreach (Celestial b in o.Bodies)
        {
            if (b == self) continue;
            N.Vector3 bc = b.Centre.ToNumerics();
            if (N.Vector3.Distance(p, bc) < b.AtmosphereRadius + b.Ceiling + Warping.Clearance || Crosses(p, centre, bc, b.GlobeRadius + 200f)) return false;
        }
        foreach (var (body, shell) in o.OtherSolids)
        {
            N.Vector3 bc = shell.Position.ToNumerics();
            if (N.Vector3.Distance(p, bc) < (float)body.Radius + Warping.Clearance || Crosses(p, centre, bc, (float)body.Radius + 200f)) return false;
        }
        foreach (Vessel w in o.Wrecks)
            if (N.Vector3.Distance(p, w.Body.InParentPosition) < Warping.WreckClearance) return false;
        return true;
    }

    /// <summary>The segment a to b passes within r of c (its ends excepted: b is what it faces).</summary>
    static bool Crosses(N.Vector3 a, N.Vector3 b, N.Vector3 c, float r)
    {
        N.Vector3 ab = b - a;
        float t = Math.Clamp(N.Vector3.Dot(c - a, ab) / MathF.Max(ab.LengthSquared(), 1e-6f), 0f, 1f);
        return t > 0f && t < 1f && N.Vector3.Distance(a + ab * t, c) < r;
    }
}
