using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using Slice.Worlds;
using N = System.Numerics;
using Survivor = Slice.Player.Survivor;

namespace Slice.Orbit;

/// <summary>
/// A teleporter the sleepers have built, somewhere to be sent (DESIGN.md "Teleporters and portals"): its structure's record id and name,
/// its block's cell, the world it is on and its star; the structure in play, or null while its record waits in the ledger (a world out
/// of play), with that world's body (its place in its system's list) and whether it is the surface or the orbit.
/// </summary>
public sealed record TeleportPad(string Id, Int3 Cell, string Name, string World, int Star, Vessel Vessel, int Body = -1, bool Surface = false);

/// <summary>
/// Teleporters (owner, 12 Nov: "Networked teleporters and portals, with no range limit"): every teleporter the sleepers have built is a
/// destination, on any structure, any world, any star. A sleeper on a pad picks one; the structure sent from pays the whole send at
/// once off its capacitor bank (power.json "send"), or nothing happens; idle, and at the end it arrives at, nothing is drawn. The send
/// is a jump with no carrier (<see cref="Jump"/>): the destination's world is woken, or made as a fold's is (<see cref="AwayMaking"/>),
/// its structure put back from the ledger, and the sleeper arrives standing on its pad, the one way a sleeper's world changes
/// (<see cref="Enter"/>). The one rule for the pad gone to: the arrival waits while anyone stands on it.
/// Faction teleporters wait for faction bases.
/// </summary>
public partial class Spaceflight
{
    /// <summary>The teleporter's function (the blocks', and a send's jump's).</summary>
    public const string Teleporter = "teleporter";

    /// <summary>Over its block's floor, m: where a sleeper's feet are put on a teleporter's pad (above every style's pad).</summary>
    const float PadFeet = 0.3f;

    /// <summary>How near a sleeper's feet stand to a pad's middle to be on it, m.</summary>
    const float OnPad = 0.75f;

    /// <summary>A teleporter's pad in its structure (structure metres): its middle, just over the pad.</summary>
    public static N.Vector3 PadAt(Structure s, Int3 cell, in Block b)
    {
        N.Vector3 up = Orientations.ToWorld(b.Rot, Dir.PosY).Normal();
        return (s.CentreOf(cell, b) - up * (s.TypeOf(b).Size.Y * 0.5f)) * s.Grid.CellSize + up * PadFeet;
    }

    /// <summary>A teleporter's pad in its structure's world.</summary>
    static N.Vector3 PadInWorld(Vessel v, Int3 cell) => v.Structure.TryGet(cell, out Block b) ? v.Body.InParentPoint(PadAt(v.Structure, cell, b)) : v.Body.InParentPosition;

    /// <summary>The sleepers' teleporter a sleeper stands on, its structure and cell; null if none.</summary>
    public (Vessel Vessel, Int3 Cell)? PadUnder(Survivor s)
    {
        N.Vector3 feet = s.Body.WorldPosition;
        foreach (Vessel v in s.Zone.Vessels)
            if (v.IsPlayers && v.SendMW > 0)
                foreach (var (cell, b) in v.Structure.Working())
                    if (v.Structure.TypeOf(b).IsTeleporter && N.Vector3.Distance(v.Body.InParentPoint(PadAt(v.Structure, cell, b)), feet) < OnPad) return (v, cell);
        return null;
    }

    /// <summary>Anyone but the sleeper sent stands on a pad: the arrival waits.</summary>
    bool Occupied(Vessel v, Int3 cell)
    {
        N.Vector3 pad = PadInWorld(v, cell);
        foreach (Slice.Player.Sleeper other in Game.Sleepers)
            if (other != Game.Local && other.Body.Zone == v.Zone && N.Vector3.Distance(other.Body.Body.WorldPosition, pad) < OnPad) return true;
        return false;
    }

    /// <summary>
    /// Every teleporter the sleepers have built, any structure, any world, any star: those in play (each world in play, in order),
    /// then those whose structures wait in the ledger.
    /// </summary>
    public List<TeleportPad> Pads()
    {
        var pads = new List<TeleportPad>();
        var inPlay = new HashSet<WorldKey>();
        foreach (SurfaceZone z in Worlds.AllZones())
        {
            inPlay.Add(Worlds.WorldKeyOf(z));
            if (!z.IsNodeReady()) continue;
            string world = WorldName(Worlds.BodyOf(z), z is OrbitZone);
            foreach (Vessel v in z.Vessels)
                if (v.IsPlayers && v.SendMW > 0)
                    foreach (var (cell, b) in v.Structure.Working())
                        if (v.Structure.TypeOf(b).IsTeleporter) pads.Add(new TeleportPad(Seeds.Record(v.Id), cell, v.Name, world, Worlds.SystemOf(z).Stars.Here, v));
        }
        foreach (WorldKey zone in Worlds.Ledger.Zones())
        {
            if (zone.Kind != WorldKind.Anchored || inPlay.Contains(zone) || StarOf(zone.Anchor.System) is not (>= 0 and var star)) continue;
            var system = Worlds.Profile.System(star);
            int body = Enumerable.Range(0, system.Bodies.Count).FirstOrDefault(i => system.Bodies[i].Anchor == zone.Anchor, -1);
            if (body < 0) continue;
            bool surface = zone.Layer == PlanetSurface.Skies.Layer.Surface;
            foreach (var (id, type, claim, place, _) in Worlds.Ledger.KeptIn(zone))
            {
                if (type != "structure" || !claim.Ours || place.Blueprint == null || Worlds.Find(id) != null) continue;
                BlueprintData kept = KeptBlueprint(id, place.Blueprint);
                foreach (BlueprintBlock k in kept.Blocks)
                    if (k.Type == Teleporter && (k.Flags & BlockFlags.Broken) == 0) pads.Add(new TeleportPad(id, k.Pos, kept.Name, WorldName(system.Bodies[body], !surface), star, null, body, surface));
            }
        }
        return pads;
    }

    /// <summary>The galaxy catalogue's entry for a system's root key (what lasts keys a system by), or -1.</summary>
    int StarOf(ulong system)
    {
        for (int i = 0; i < Stars.Galaxy.Stars.Length; i++)
            if (PlanetSurface.Skies.Anchor.Root(Stars.Galaxy, i).Key == system) return i;
        return -1;
    }

    /// <summary>How far a pad is from the sleeper, for the panel: metres on the same world, light years to another star, none to another world of this one.</summary>
    public string Away(TeleportPad pad)
    {
        Survivor s = Game.Local.Body;
        if (pad.Star != StarHere) return $"{Stars.Galaxy.Name(pad.Star).ToUpperInvariant()}  {LightYearsTo(pad.Star):F1} LY";
        if (pad.Vessel?.Zone != s.Zone) return "";
        float m = N.Vector3.Distance(PadInWorld(pad.Vessel, pad.Cell), s.Body.WorldPosition);
        return m < 1000 ? $"{m:F0} M" : $"{m / 1000:F1} KM";
    }

    static string WorldName(PlanetSurface.Skies.Orbiter body, bool orbit) => Charts.Tidy(body.Name).ToUpperInvariant() + (orbit ? " ORBIT" : "");

    /// <summary>Structures waiting in the ledger read for their teleporters, once a blueprint.</summary>
    readonly Dictionary<string, (string Text, BlueprintData Data)> _kept = new();

    BlueprintData KeptBlueprint(string id, string text)
    {
        if (_kept.TryGetValue(id, out var k) && ReferenceEquals(k.Text, text)) return k.Data;
        BlueprintData data = Blueprint.Parse(text);
        _kept[id] = (text, data);
        return data;
    }

    /// <summary>
    /// Sends the local sleeper from the pad they stand on to <paramref name="to"/>. Null once sent; else what stops it, as the panel
    /// shows it: SENDING (a send or a jump under way), OFF PAD, HERE, POWER OFF, CAP (its bank can't pay the send: nothing is taken).
    /// </summary>
    public string Teleport(TeleportPad to)
    {
        if (Jumping?.Running == true) return "SENDING";
        if (PadUnder(Game.Local.Body) is not var (from, cell)) return "OFF PAD";
        if (to.Vessel == from && to.Cell == cell) return "HERE";
        if (!from.PowerOn) return "POWER OFF";
        if (from.IsWreck || !from.Power.Send(from.SendMW)) return "CAP";
        double seconds = from.Power.Rules.SendSeconds;
        Lit(from, cell, seconds);
        Send(Teleporter, seconds, new PadDestination(this, to));
        return null;
    }

    /// <summary>Every send so far (tests read these).</summary>
    public IEnumerable<Jump> Sends => Jumps.Where(j => j.Drive == Teleporter);

    // ---- The pads' lights -----------------------------------------------------------------------

    readonly List<(Vessel Vessel, Int3 Cell, double Left)> _lit = new();

    /// <summary>A pad's lights run (its look's spool held) for so long: the one sending, the one arrived at.</summary>
    void Lit(Vessel v, Int3 cell, double seconds)
    {
        v.Structure.SpinInput(cell, true);
        _lit.Add((v, cell, seconds));
    }

    /// <summary>Once a physics tick: the pads' lights let go as their time runs out.</summary>
    void TickLit(double dt)
    {
        for (int i = _lit.Count - 1; i >= 0; i--)
        {
            var (v, cell, left) = _lit[i];
            if ((left -= dt) > 0)
            {
                _lit[i] = (v, cell, left);
                continue;
            }
            v.Structure.SpinInput(cell, false);
            _lit.RemoveAt(i);
        }
    }

    /// <summary>
    /// A send's destination: a pad in play, or one whose structure waits in the ledger, its world (and its system, out among the stars)
    /// made as a fold makes them and its things put back before the arrival, so the pad stands there to arrive on. Ready once that is
    /// done and nobody stands on the pad.
    /// </summary>
    sealed class PadDestination : IJumpDestination
    {
        readonly Spaceflight _f;
        readonly TeleportPad _pad;
        AwayMaking _away;
        Vessel _vessel;
        SurfaceZone _zone;

        public PadDestination(Spaceflight flight, TeleportPad pad)
        {
            _f = flight;
            _pad = pad;
        }

        public string Name => $"{_pad.Name} ({_pad.World})";

        public SurfaceZone Zone => _zone ?? _away?.Zone;

        public void Begin(Spaceflight flight)
        {
            if (_pad.Vessel != null) (_vessel, _zone) = (_pad.Vessel, _pad.Vessel.Zone);
            else _away = new AwayMaking(flight, _pad.Star, system => system.Bodies[_pad.Body]);
        }

        public bool Step(Spaceflight flight)
        {
            if (_vessel == null)
            {
                if (!_away.Step(flight)) return false;
                SurfaceZone ground = _pad.Surface ? WorldManager.CelestialOf(_away.Orbit, _away.Body)?.Surface : null;
                if (ground != null && !ground.Arrived)
                {
                    if (!ground.Making) ground.Make();
                    if (!ground.TryArrive()) return false;
                }
                _zone = ground ?? _away.Orbit;
                // Its things in play now (the system arrives with the sleeper's arrival: Left), so the pad's structure stands there.
                WorldManager.SystemInPlay here = flight.Worlds.SystemOf(_zone);
                here.Arrived = true;
                flight.Worlds.Restore(here);
                _vessel = flight.Worlds.Find(_pad.Id) ?? throw new InvalidOperationException($"teleport: {_pad.Id} didn't come back from the ledger");
            }
            return !flight.Occupied(_vessel, _pad.Cell);
        }

        /// <summary>Standing on the pad, aboard its structure.</summary>
        public JumpArrival Arrival(Spaceflight flight, Vessel carrier)
        {
            (_zone as OrbitZone)?.Move();
            return new JumpArrival(_zone, PadInWorld(_vessel, _pad.Cell), _vessel.Body.InParentRotation, _vessel);
        }

        /// <summary>
        /// Arrived: the pad's lights run a moment; the world sent from hidden and parked by its points as it was (a surface left is hidden
        /// as the arrival went); another star's, as a fold leaves it.
        /// </summary>
        public void Left(Spaceflight flight, SurfaceZone from)
        {
            flight.Lit(_vessel, _pad.Cell, 1.0);
            // An orbit left for another world than its own ground hidden as a warp leaves it (Enter hid the rest).
            if (from is OrbitZone left && left != _zone && !left.Bodies.Exists(c => c.Surface == _zone)) flight.LeaveOrbit(from);
            if (_away != null) _away.Left(flight, from);
            else if (from != null && flight.Worlds.SystemOf(from) != flight.Worlds.SystemOf(_zone)) flight.IntoSystem(from, _zone);
            (_away, _vessel, _zone) = (null, null, null);
        }

        public void Dropped(Spaceflight flight)
        {
            _away?.Dropped(flight);
            (_away, _vessel, _zone) = (null, null, null);
        }
    }
}
