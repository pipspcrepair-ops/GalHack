using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using ShipHandling.Handling;

namespace Slice.Vessels;

/// <summary>
/// A vessel's moving parts, drawn from what the physics did this tick: its landing legs stood as far out as
/// they are (the gear blocks' own pieces: <see cref="Structure.SetLeg"/>), and a flame from each thruster sized
/// by how hard the handling model is using it (after the physics sandbox's flames). Presentation only.
/// </summary>
public partial class VesselFx : Node3D
{
    static readonly Color Flame = new("ffb347");
    static StandardMaterial3D _flame;

    Vessel _vessel;
    readonly List<(MeshInstance3D flame, Vector3 nozzle, Vector3 exhaust, Vector3 push)> _flames = new();
    /// <summary>The engines those were made for.</summary>
    List<(Vector3 at, Vector3 push)> _nozzles;

    /// <summary>Extra flame on every engine, 0..1 (the pod's retro burn on the way down).</summary>
    public float Burn;

    /// <summary>Made for a vessel as it stands: again after an edit, its flames only if its engines are not the same ones.</summary>
    public void Setup(Vessel vessel)
    {
        _vessel = vessel;
        _flame ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(Flame, 0.85f), EmissionEnabled = true, Emission = Flame, EmissionEnergyMultiplier = 3f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            RenderPriority = GalHack.Structures.Presentation.DamageFx.NearPriority,
        };
        ListLegs();
        if (vessel.Spec == null)
        {
            Clear();
            return;
        }

        float cell = vessel.Structure.Grid.CellSize;
        var nozzles = new List<(Vector3 at, Vector3 push)>();
        foreach (ThrusterSpec t in vessel.Spec.Thrusters) nozzles.Add((t.Position, t.Facing.Normalized()));
        if (nozzles.Count == 0)
        {
            // No engines (the escape pod): its one-shot retro packs fire from under the floor's corners.
            var (min, max) = vessel.Structure.Bounds();
            for (int i = 0; i < 4; i++)
                nozzles.Add((new Vector3((i % 2 == 0 ? min.X + 1 : max.X - 1) * cell, (min.Y - 0.5f) * cell, (i / 2 == 0 ? min.Z + 1 : max.Z - 1) * cell), Vector3.Up));
        }
        if (_nozzles != null && nozzles.SequenceEqual(_nozzles)) return;
        Clear();
        _nozzles = nozzles;
        foreach (var (position, facing) in nozzles)
        {
            Vector3 push = facing, exhaust = -push;
            var flame = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = cell * 0.32f, BottomRadius = 0.02f, Height = 1f, RadialSegments = 10, Rings = 1 },
                MaterialOverride = _flame,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Basis = push.Dot(Vector3.Up) < -0.999f ? new Basis(Vector3.Right, Mathf.Pi) : new Basis(new Quaternion(Vector3.Up, push)),
                Visible = false,
            };
            AddChild(flame);
            _flames.Add((flame, position + exhaust * (cell * 0.5f), exhaust, push));
        }
        Refresh();
    }

    void Clear()
    {
        foreach (Node child in GetChildren()) child.QueueFree();
        _flames.Clear();
        _nozzles = null;
    }

    public override void _PhysicsProcess(double delta) => Refresh();

    float _kick;
    static readonly RandomNumberGenerator Scatter = new() { Seed = 77 };

    /// <summary>Engines near the ground blow up a ring of dust under the vessel as it lands or lifts off.</summary>
    void Kick(float dt, float lift)
    {
        lift = Mathf.Max(lift, Burn);
        if (lift < 0.15f || (_kick -= dt) > 0f || _vessel.Zone is not { HasGround: true } || _vessel.AboveGround > 9f) return;
        _kick = 0.09f;
        Vector3 at = _vessel.Body.WorldPosition.ToGodot();
        float angle = Scatter.Randf() * Mathf.Tau, reach = 2f + Scatter.Randf() * 3f;
        Vector3 spot = _vessel.Zone.Grounds.NaturalAt(at.X + Mathf.Cos(angle) * reach, at.Z + Mathf.Sin(angle) * reach);
        if (_vessel.Zone.Water.LiquidAt(spot.X, spot.Z, out _)) return;
        Color tint = _vessel.Zone.Planet.Look.Dust;
        _vessel.Zone.Dust.Puff(spot + Vector3.Up * 0.3f, new Color(tint.R, tint.G, tint.B, 1f), 2.4f);
    }

    void Refresh()
    {
        if (_vessel?.Flight == null) return;
        bool live = !_vessel.IsWreck && !_vessel.Body.Asleep && _vessel.Structure.Core != null;
        // A retro burn draws flames longer than any thruster's, and from a sleeping body too.
        Vector3 thrust = _vessel.Flight.State.ThrustLocal;
        float boost = _vessel.Flight.State.Boosting ? 1.5f : 1f;
        Kick((float)GetPhysicsProcessDeltaTime(), live ? Mathf.Clamp(thrust.Y / 10f, 0f, 1f) : 0f);
        foreach (var (flame, nozzle, exhaust, push) in _flames)
        {
            float effort = live ? Mathf.Clamp(thrust.Dot(push) / 10f, 0f, 1f) : 0f;
            float length = effort > 0.03f ? 0.3f + 2.7f * effort * boost : 0f;
            if (Burn > 0f) length = Mathf.Max(length, 2.5f + 3.5f * Burn);
            flame.Visible = length > 0.05f;
            flame.Scale = new Vector3(1f, Mathf.Max(length, 0.01f), 1f);
            flame.Position = nozzle + exhaust * (length * 0.5f);
        }
        Stand((float)GetPhysicsProcessDeltaTime());
    }

    /// <summary>One gear block: where its leg hangs, the leg it has, and how it stood when it was last set.</summary>
    sealed class Leg
    {
        public Int3 At;
        public LandingLeg Form;
        public LegStand Was, Now = LegStand.Folded;
        /// <summary>How long it has been all the way out, s, while it settles; past that it is at rest.</summary>
        public float Out = Settle;
        /// <summary>It has been set as it stands, at once: one that comes into the game standing doesn't unfold.</summary>
        public bool Set;
    }

    readonly List<Leg> _legs = new();

    /// <summary>How long big gear takes to settle at the end of its way out, and a shoe to turn as the ground does, most of the way, s.</summary>
    const float Settle = 0.3f, Turning = 0.15f;

    /// <summary>
    /// Its gear blocks, in the order its legs are in (<see cref="PhysicsSandbox.Bridges.StructureVessel.LandingGear"/>), each as it stood if it was there before. One that lies on its side or its
    /// back has no way to put a leg down: it is drawn folded.
    /// </summary>
    void ListLegs()
    {
        Structure s = _vessel.Structure;
        var was = _legs.ToDictionary(l => l.At);
        _legs.Clear();
        if (_vessel.Spec != null)
            foreach (var (at, b) in s.Working())
                if (s.TypeOf(b) is { Function: "gear" } t)
                    _legs.Add(was.Remove(at, out Leg leg) ? leg : new Leg { At = at, Form = Orientations.ToWorld(b.Rot, Dir.PosY) == Dir.PosY ? LandingLeg.Of(t.Size.X, t.Size.Z) : null });
        foreach (Leg gone in was.Values) s.SetLeg(gone.At, null);
    }

    /// <summary>
    /// Stands each leg as the physics has it: out as far as its foot is, its shoe turning to the ground's way. In the air it eases out and in, and big gear settles at the end of it
    /// (owner, 21 Dec). A leg at rest is left alone.
    /// </summary>
    void Stand(float dt)
    {
        if (_legs.Count == 0) return;
        LandingGear gear = _vessel.Controller?.Gear;
        for (int i = 0; i < _legs.Count; i++)
        {
            Leg leg = _legs[i];
            LegStand to = LegStand.Folded;
            if (gear != null && i < gear.Count && leg.Form != null && gear.Extension > 0f)
            {
                float whole = gear.Leg(i).Length, eased = gear.Extension * gear.Extension * (3f - 2f * gear.Extension);
                if (gear.Extension < 1f) leg.Out = 0f;
                else if (leg.Out < Settle) leg.Out += dt;
                float past = leg.Out < Settle && gear.Extension >= 1f ? leg.Form.Settles * Mathf.Sin(Mathf.Pi * leg.Out / Settle) : 0f;
                float drop = gear.FootFound[i] ? System.Numerics.Vector3.Dot(_vessel.Body.InParentPoint(gear.Leg(i).Hip) - gear.FootGround[i], MathX.Up(_vessel.Body.InParentRotation)) : float.PositiveInfinity;
                // (never further than what is under it)
                float reach = Mathf.Clamp(drop, 0f, whole * eased + past);
                System.Numerics.Vector3 up = gear.FootFound[i] ? System.Numerics.Vector3.Transform(gear.FootFacing[i], System.Numerics.Quaternion.Conjugate(_vessel.Body.InParentRotation)) : System.Numerics.Vector3.UnitY;
                if (leg.Set && System.Numerics.Vector3.DistanceSquared(up, leg.Now.Up) > 1e-6f) up = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Lerp(leg.Now.Up, up, Mathf.Min(1f, dt / Turning)));
                to = new(reach, up);
            }
            LegStand from = leg.Set ? leg.Now : to;
            leg.Set = true;
            if (Same(to, leg.Now) && Same(leg.Was, leg.Now)) continue;
            (leg.Was, leg.Now) = (from, to);
            _vessel.Structure.SetLeg(leg.At, (from, to));
        }
    }

    /// <summary>As good as the same stand: a craft at rest stirs by less.</summary>
    static bool Same(in LegStand a, in LegStand b) => Mathf.Abs(a.Out - b.Out) < 1e-4f && System.Numerics.Vector3.DistanceSquared(a.Up, b.Up) < 1e-7f;
}
