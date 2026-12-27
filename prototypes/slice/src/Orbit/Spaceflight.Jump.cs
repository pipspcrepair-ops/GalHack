using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using Godot;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using Survivor = Slice.Player.Survivor;

namespace Slice.Orbit;

/// <summary>
/// Running a <see cref="Jump"/>: the spool on the structure's power, the tunnel while the destination is made, the
/// arrival through the ledger and the handover, and what becomes of the zone left. The warp drive and the fold drive
/// both start theirs here (<see cref="StartJump"/>), each with its own <see cref="IJumpDestination"/>.
/// </summary>
public partial class Spaceflight
{
    /// <summary>The jump under way, or the last one (see <see cref="Jump.Running"/>).</summary>
    public Jump Jumping { get; private set; }

    /// <summary>Every jump so far, in order (tests read these).</summary>
    public readonly List<Jump> Jumps = new();

    /// <summary>Most a tick's arrival work took on the main thread, ms (tests read it).</summary>
    public double WorstArrivalMs { get; private set; }


    (int Items, int Blocks) _jumpTotals; // (its items the more by what its generators had taken by then: they take more while its world is made)
    string _arrivalLaps = "";
    (Jump, SurfaceZone)? _leaving;

    /// <summary>
    /// Spools a drive on a structure for a jump of so far (its fuel's unit), with at least <paramref name="tripSeconds"/> in
    /// the tunnel, to <paramref name="to"/>. Null once it spools; else what stops it, as the console says it.
    /// </summary>
    public string StartJump(Vessel carrier, string drive, double distance, double tripSeconds, IJumpDestination to)
    {
        if (Jumping?.Running == true) return "SPOOLING";
        if (carrier?.Power == null) return "NOT FITTED";
        string no = carrier.Power.Engage(drive, distance);
        if (no != null) return no;
        var j = new Jump(carrier, drive, distance, tripSeconds, to) { From = Game.Zone };
        j.OnJumped = (function, _) => j.Fired |= function == drive;
        carrier.Power.Jumped += j.OnJumped;
        Jumping = j;
        Jumps.Add(j);
        to.Begin(this);
        GD.Print($"[jump: {drive} spooling for {to.Name}, {distance:F2} {carrier.Power.Range(drive)?.Unit}, {tripSeconds:F1} s in the tunnel at least]");
        return null;
    }

    /// <summary>Calls the jump off while it spools (later it is committed). Nothing burns.</summary>
    public void CancelJump(string why = "CANCELLED")
    {
        Jump j = Jumping;
        if (j?.Now != Jump.Stage.Spool) return;
        j.Carrier.Power.Disengage();
        Stop(j, why);
    }

    void Stop(Jump j, string why)
    {
        End(j, Jump.Stage.Cancelled);
        j.Trouble = why;
        j.To.Dropped(this);
        GD.Print($"[jump to {j.To.Name} called off: {why}]");
    }

    void End(Jump j, Jump.Stage stage)
    {
        j.Now = stage;
        if (j.Carrier != null) j.Carrier.Power.Jumped -= j.OnJumped;
        j.LetGo();
    }

    /// <summary>
    /// Sends the sleeper alone (a teleport, already paid for) to <paramref name="to"/>: straight into the tunnel for at least
    /// <paramref name="tripSeconds"/>, and until the destination is ready.
    /// </summary>
    Jump Send(string by, double tripSeconds, IJumpDestination to)
    {
        var j = new Jump(null, by, 0, tripSeconds, to) { From = Game.Zone, Now = Jump.Stage.Tunnel, Spooled = 1, Fired = true };
        Jumping = j;
        Jumps.Add(j);
        to.Begin(this);
        GD.Print($"[jump: {by} sending to {to.Name}, {tripSeconds:F1} s in the tunnel at least]");
        return j;
    }

    /// <summary>What the next jump is aimed at, picked on the map (one body or one star; picking another replaces it), or null.</summary>
    public JumpTarget Target { get; set; }

    /// <summary>
    /// The jump key (J), and the map panel's button that shows it: a jump spooling is called off; else the warp to the
    /// target body or the fold to the target star starts. The readout, as the console says it: CANCELLED, the spool and
    /// its time left from the drive, or what stops it. <see cref="Spooling"/> tells the two apart.
    /// </summary>
    public string JumpKey(Vessel carrier)
    {
        if (Jumping?.Now == Jump.Stage.Spool)
        {
            CancelJump();
            return "CANCELLED";
        }
        string no = Target switch
        {
            null => "NO TARGET",
            { Body: { } body } => Warp(body, carrier),
            _ => FoldTo(Target.Star, carrier),
        };
        return no ?? $"SPOOLING {Jumping.Carrier.Power.SpoolLeft:F0} S";
    }

    /// <summary>A jump's drive is spooling.</summary>
    public bool Spooling => Jumping?.Now == Jump.Stage.Spool;

    /// <summary>Once a physics tick: the destination set up a piece at a time, the spool, the tunnel, the arrival.</summary>
    void TickJump(double dt)
    {
        if (_leaving is var (done, left))
        {
            // The tick after the arrival: the zone left goes as the destination says.
            _leaving = null;
            var watch = Stopwatch.StartNew();
            done.To.Left(this, left);
            WorstArrivalMs = Math.Max(WorstArrivalMs, watch.Elapsed.TotalMilliseconds);
            GD.Print($"[jump: {left.Name} left behind in {watch.Elapsed.TotalMilliseconds:F1} ms]");
        }
        Jump j = Jumping;
        if (j?.Running != true) return;
        long started = Stopwatch.GetTimestamp();
        if (!j.Ready)
        {
            Worlds.Doing = null;
            j.Ready = j.To.Step(this);
            double ms = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (ms > j.LongestStepMs) (j.LongestStepMs, j.LongestStep) = (ms, Worlds.Doing ?? "");
        }
        StructurePower p = j.Carrier?.Power;
        switch (j.Now)
        {
            case Jump.Stage.Spool:
                if (j.Fired)
                {
                    j.Burnt = p.LastJump?.Burnt ?? 0;
                    j.Spooled = 1;
                    j.TakeHold();
                    j.Now = Jump.Stage.Tunnel;
                    GD.Print($"[jump: into the tunnel, {j.Burnt} burnt]");
                }
                else if (!p.Engaged(j.Drive)) Stop(j, p.Missing(j.Drive) ?? "NO POWER");
                else if (Game.Zone != j.From) { p.Disengage(); Stop(j, "LEFT SPACE"); }
                else if (j.To.Holds(this, j.Carrier) is string why)
                {
                    // Turned off its target, or moving where its drive must be still: it winds down as J does, nothing burnt, and the visor says why.
                    p.Disengage();
                    GD.Print($"[jump: the wind-up lost, {HoldSeen}]");
                    Stop(j, why);
                    Game.Say($"WARP STOPPED · {why}", Slice.Game.Tones.Warning);
                }
                else j.Spooled = p.SpoolShare;
                break;
            case Jump.Stage.Tunnel:
                j.InTunnel += dt;
                if (j.Carrier != null) Hold(j);
                if (!j.Ready) break;
                if (!j.Woken)
                {
                    // The zone it goes to runs from now, under the tunnel (a running point of the jump's): the arrival's own tick only moves it.
                    j.Woken = true;
                    if (j.To.Zone != Game.Zone)
                    {
                        j.To.Zone.Camera = Game.Camera; // what it draws for itself (its weather's looks) faces the one camera from its first tick
                        var woke = Stopwatch.StartNew();
                        Worlds.Settle();
                        double run = woke.Elapsed.TotalMilliseconds;
                        j.To.Zone.Visible = true;
                        GD.Print($"[jump: {j.To.Zone.Name} woken under the tunnel, {run:F1} ms, shown {woke.Elapsed.TotalMilliseconds - run:F1} ms]");
                    }
                }
                else if (j.InTunnel >= j.TripSeconds) BeginArrival(j);
                break;
        }
        WorstArrivalMs = Math.Max(WorstArrivalMs, j.Holding || j.Now == Jump.Stage.Done ? Stopwatch.GetElapsedTime(started).TotalMilliseconds : 0);
    }

    /// <summary>Held still in the tunnel where it went in, and nothing else moves it.</summary>
    static void Hold(Jump j)
    {
        var b = j.Carrier.Body;
        if (b.Frame != j.HeldIn) j.TakeHold(); // (it changed hands: held on where it is, in what holds it now)
        b.InParentPosition = j.HeldAt;
        b.InParentRotation = j.HeldTurn;
        b.InParentVelocity = N.Vector3.Zero;
        b.InParentAngularVelocity = N.Vector3.Zero;
        j.Carrier.Binding.Teleport();
    }

    /// <summary>Out of the tunnel: where it arrives is worked out now, and it arrives at once (its record saved later by the commit queue).</summary>
    void BeginArrival(Jump j)
    {
        JumpArrival a = j.To.Arrival(this, j.Carrier);
        j.Arrived = a;
        if (a.Zone != Game.Zone)
        {
            _jumpTotals = Worlds.TotalsKept();
            _jumpTotals.Items += j.Carrier?.Power.FuelTaken ?? 0;
        }
        Arrive(j, a);
    }

    /// <summary>
    /// The structure and everyone aboard, at rest at the arrival, in its zone; or, with no carrier, the sleeper alone into it by the one
    /// way a sleeper's world changes (<see cref="Enter"/>), standing aboard what the arrival says. The zone left goes as the destination says.
    /// </summary>
    void Arrive(Jump j, JumpArrival a)
    {
        var watch = Stopwatch.StartNew();
        Slice.Game.Game g = Game;
        SurfaceZone from = g.Zone, to = a.Zone;
        Survivor s = g.Local.Body;
        Vessel v = j.Carrier;
        if (v != null) v.Body.InParentAngularVelocity = N.Vector3.Zero;
        // Standing aboard what the arrival says: the sleeper's record into its cabin, by the ledger's move.
        void Board()
        {
            if (a.Aboard is not { } on) return;
            if (!Worlds.Ledger.Move(Worlds.Holders().ToList(), Crosser(null), Worlds.CabinKeyOf(on), attach: () => s.PlaceAboard(on, on.Body.FromWorld(a.Position)))) Refused();
        }
        if (v == null)
        {
            if (to == from)
            {
                Board();
                j.To.Left(this, null); // sent within its own world: the destination only lets go
            }
            else
            {
                s.LetGo(); // out of a seat or a pod first: a held body rests on what holds it
                s.LeaveAll(); // off the structure it was sent from, into its world's frame, to move alone
                if (!Move(from, to, s, null, a.Position, a.Rotation, N.Vector3.Zero, join => Enter(from, to, join)))
                {
                    Refused();
                    Stop(j, "REFUSED");
                    return;
                }
                _arrivalLaps = _steps;
                Board();
                if (to is OrbitZone into)
                {
                    if (from is not OrbitZone && into.Home.Surface != from) ShowSurface(false); // another body's orbit: the ground left is not the one below
                    InOrbitOf(into);
                }
            }
        }
        else if (to == from)
        {
            v.LeaveAll();
            v.Body.InParentPosition = a.Position;
            v.Body.InParentRotation = a.Rotation;
            v.Body.InParentVelocity = N.Vector3.Zero;
            v.Binding.Teleport();
            if (s.Body.IsIn(v.Body)) s.Node.ResetPhysicsInterpolation();
            j.To.Left(this, null); // a short-range warp stays in its zone: the destination only lets go
        }
        else
        {
            StreamAhead(false, default);
            to.Visible = true;
            double shown = watch.Elapsed.TotalMilliseconds;
            if (!Move(from, to, s, v, a.Position, a.Rotation, N.Vector3.Zero))
            {
                Refused();
                Stop(j, "REFUSED");
                return;
            }
            double moved = watch.Elapsed.TotalMilliseconds;
            Worlds.Settle(); // the world left parks the same tick, unless a point stays on it
            if (to is OrbitZone orbit) InOrbitOf(orbit);
            _arrivalLaps = $"shown {shown:F1}, moved {moved - shown:F1}, settled {watch.Elapsed.TotalMilliseconds - moved:F1}";
        }
        End(j, Jump.Stage.Done);
        if (to != from)
        {
            _leaving = (j, from);
            j.Audit = Worlds.Ledger.Audit(Worlds.Holders(), (_jumpTotals.Items - (j.Carrier?.Power.FuelTaken ?? 0), _jumpTotals.Blocks), Worlds.TotalsKept());
            foreach (string problem in j.Audit) GD.PrintErr($"jump audit: {problem}");
        }
        GD.Print($"[jump: arrived at {j.To.Name} in {to.Name} after {j.InTunnel:F1} s in the tunnel, {watch.Elapsed.TotalMilliseconds:F1} ms: {_arrivalLaps}; the slowest piece of making it {j.LongestStepMs:F1} ms, {j.LongestStep}]");
    }

    /// <summary>
    /// The orbit you fly in is now this one: the seam starts over in its terms, its own body the one below till you are in a
    /// moon's reach (<see cref="Near"/>).
    /// </summary>
    void InOrbitOf(OrbitZone orbit)
    {
        Orbit = orbit;
        _here = orbit.Home;
        _band = 0f; // the next frame lays it all out as space (AllSpace)
        _wreckNext = 0; // its wrecks fade by their own records
        _sky = null;
        Game.Camera.Far = Rules.Space.CameraFar;
    }
}
