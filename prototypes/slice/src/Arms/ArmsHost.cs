using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Arms;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Items;
using Slice.Places;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using Wildlife;
using HitKind = GalHack.Arms.HitKind;
using ForceKind = GalHack.Physics.ForceKind;
using Layers = GalHack.Physics.Layers;
using N = System.Numerics;

namespace Slice.Arms;

/// <summary>A gun of a structure's as its shots know it: the vessel, and the block they leave, the only one of its blocks they look past.</summary>
public sealed record Mount(Vessel Vessel, Int3 At) : IPartOf
{
    public object Whole => Vessel;
}

/// <summary>
/// The hand weapon layer in the slice: the player's guns (shared/Arms rows and their <see cref="Gun"/>
/// state), the pool of shots in flight, and the world those shots fly in. It answers the shots'
/// questions (<see cref="IShotWorld"/>) with the slice's own: the voxel ground and its colliders,
/// structures and their blocks (<see cref="VesselDamage.Shot"/> and <see cref="VesselDamage.Blast"/>),
/// creatures (wildlife's damage, noise and fright), townsfolk, and every sleeper (self-harm and friendly fire by weapons.json).
/// Every shot flies at a speed you can see. Nothing here is about any one weapon: each is a row of
/// parts, and the parts are handled once, here and in shared/Arms.
/// </summary>
public partial class ArmsHost : Node3D, IShotWorld, IAfflicted
{
    /// <summary>The world it is the arms of (one each, made with it: <see cref="SurfaceZone.Arms"/>): its shots fly and land there alone.</summary>
    public SurfaceZone Zone;
    Game.Game Game => Zone.Game;

    public Armoury Table { get; private set; }
    /// <summary>The shots of the world they fly in (<see cref="SurfaceZone.Shots"/>): it holds them, and moves them as it wraps.</summary>
    public ShotPool Pool => Zone.Shots;
    public readonly Afflictions Effects = new(64);
    public ArmsFx Fx { get; private set; }
    /// <summary>Its muzzle flashes, tracers, beams and impacts: drawn where its shots are, in its world.</summary>
    public ShotFx Flashes { get; private set; }
    public GunSounds Sounds { get; private set; }

    /// <summary>A sound's pitch, heard only (a round's spread is its shooter's own: <see cref="SpreadOf"/>).</summary>
    readonly Rng _rng = new(3); // its sounds' spread (an effect)

    /// <summary>
    /// The stream a shooter's rounds and flame licks spread by: their own, seeded from their world (a creature's kit's, a
    /// townsperson's, a sleeper's), so a world's fight turns only on its own seed and what is done in it (ARCHITECTURE.md rule 12).
    /// A shot with no shooter (tests) draws the same spread each time.
    /// </summary>
    Rng SpreadOf(object shooter) => shooter switch
    {
        Sleeper s => s.Spread,
        Creature c when People.KitOf(c) is { } k => k.Rng,
        Town.Person p when p.Spread != null => p.Spread,
        _ => Rng.For(0, "a shot no one fired"),
    };

    // ---- For tests: what has happened so far ----
    public int Fired, Hits, CreatureHits, BlockHits, GroundHits, PlayerHits, PersonHits, Blasts, Bounces, Sticks, Placements, Trips, ArcJumps, ConeHits, DotTicks, Releases, Refused;
    public float PlayerDamage;
    /// <summary>The last physics tick's cost of moving every shot (ms) and what it allocated on this thread (bytes).</summary>
    public double LastStepMs { get; private set; }
    public long LastStepBytes { get; private set; }
    /// <summary>Every harm dealt: what kind of thing, the thing, how much (before armour).</summary>
    public event Action<HitKind, object, float> Dealt;

    public override void _Ready()
    {
        Table = Zone.Data.Arms;
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;

        Fx = new ArmsFx { Name = "ShotLooks" };
        AddChild(Fx);
        var rows = Table.All.Concat(Zone.Data.Mounts.All).ToList();
        Fx.Setup(() => Zone.Shots, rows);
        Flashes = new ShotFx { Name = "Shots" };
        AddChild(Flashes);
        Sounds = new GunSounds { Name = "GunSounds" };
        AddChild(Sounds);
        Sounds.Make(rows);
        _passed = new int[Pool.Shots.Length];
    }

    bool _warmed;

    /// <summary>
    /// The first shot's first-time work done on the first tick, unseen and unheard, far over the world: the aim's ray, a round
    /// spawned and drawn (gone a moment later), the flash and impacts, the report and the noise. The first shot then costs what the rest do.
    /// </summary>
    void Warm()
    {
        _warmed = true;
        WeaponDef d = Table.All.First(w => w.Delivery == Delivery.Bolt && w.Item != null);
        var far = new Vector3(0f, 20000f, 0f); // (far over everything: nothing there for the round to meet, past every far plane)
        Sweep(far.ToNumerics(), (far + Vector3.Up).ToNumerics(), null, 0, 0f, out _);
        int slot = Pool.Spawn(d, 0, far.ToNumerics(), (Vector3.Up * d.Speed).ToNumerics(), 0f);
        if (slot >= 0) Pool.Shots[slot].Life = 0.1f;
        Flashes.Warm(d.Feel, far);
        Sounds.Warm(d, far);
        Zone.Wildlife.Noise(far, 0f);
    }

    /// <summary>The weapons of its wildlife sims' people and machines (every sim of its world carries their <see cref="SimArms.Arming"/>).</summary>
    public SimArms People { get; }

    public ArmsHost() => People = new SimArms(this);

    public override void _PhysicsProcess(double delta)
    {
        if (!Zone.Arrived) return; // (its world still being made: nothing in it yet to fire or be hit)
        if (!_warmed) Warm();
        float dt = (float)delta;

        long bytes = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        Pool.Step(dt, this);
        if (Zone == Game.Drawn) Passing(dt); // (heard by the view's ear, in the world it draws)
        Effects.Tick(dt, this);
        LastStepMs = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
        LastStepBytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        People.Tick(dt); // (not the shots' own step: a body first seen gets its kit and model made)
    }

    /// <summary>
    /// Where a sleeper's shots leave: just ahead of their eye, low and right; the local sleeper's from the gun drawn in their hands
    /// when it shows (the view's), so a round leaves the barrel seen.
    /// </summary>
    public Vector3 Muzzle(Sleeper by) => by == Game.Local ? Game.Hands?.BarrelTip ?? SleeperTool.MuzzleOf(by.Body) : SleeperTool.MuzzleOf(by.Body);

    /// <summary>What a sleeper's flash follows: the barrel's tip as it is drawn (<see cref="Slice.Game.Game.SeenMuzzle"/>).</summary>
    Func<Vector3?> HeldBy(Sleeper by) => () => Game.SeenMuzzle(by);

    /// <summary>The point a sleeper's crosshair is on (a shot from their muzzle flies to it).</summary>
    public Vector3 AimPoint(Sleeper by, float range = 300f)
    {
        Vector3 eye = by.Body.WorldEye(), look = by.Body.WorldLook();
        return Sweep(eye.ToNumerics(), (eye + look * range).ToNumerics(), by, by.Id, 0f, out ShotHit h) ? h.Point.ToGodot() : eye + look * range;
    }

    /// <summary>A sleeper fires so many shots of a row (at a charge stage) from their muzzle, toward their crosshair: the shots are theirs.</summary>
    public void Fire(Sleeper by, WeaponDef d, int shots, int stage = 0)
    {
        Survivor sv = by.Body;
        Vector3 look = sv.WorldLook();
        Vector3 muzzle = Muzzle(by);
        // Seen from outside, the flash and the rounds are drawn from their figure's own gun, which kicks; the rounds leave from the sim's.
        HeldModel seen = Game.Hands?.BarrelTip != null && by == Game.Local ? null : CharacterModel.HeldOf(Game.FigureOf(by));
        Vector3? drawn = seen?.Muzzle;
        Vector3 aim = AimPoint(by);
        Vector3 to = aim - muzzle;
        Vector3 dir = to.Length() > 1.5f && to.Normalized().Dot(look) > 0.6f ? to.Normalized() : look;
        bool moving = new Vector2(sv.Body.InParentVelocity.X, sv.Body.InParentVelocity.Z).Length() > 1.5f;
        float spread = moving ? d.SpreadMoving : d.Spread;
        Fired += shots;
        Slice.Game.SoundCues.Cue(muzzle, 1f); // a shot is a significant sound, as a vessel gun's is (ShotFx.Fire): the sound direction marker marks it
        if (d.Cone != null)
        {
            for (int k = 0; k < shots; k++) ConeTick(d, muzzle, dir, by, by.Spread, drawn);
            Sounds.Hold(d, muzzle);
            if (Fired % 6 < shots) Flashes.Muzzle(d.Feel, drawn ?? muzzle, dir, default, 1f, HeldBy(by));
            Zone.Wildlife.Noise(muzzle, d.Noise, dir, by);
            return;
        }
        float speed = d.Speed + stage * (d.Charge?.Speed ?? 0f);
        float damage = d.Damage + stage * (d.Charge?.Damage ?? 0f);
        int pierce = stage * (d.Charge?.Pierce ?? 0);
        int count = d.Pellets?.Count ?? d.Swarm?.Count ?? 1;
        float wide = count > 1 ? d.Pellets?.Spread ?? 0f : 0f;
        for (int k = 0; k < shots; k++)
            for (int p = 0; p < count; p++)
            {
                Vector3 v = Jitter(dir, spread + wide, by.Spread) * speed;
                if (d.Delivery == Delivery.Placed) v += sv.WorldUp() * 2.5f; // an underarm throw arcs up
                int slot = Pool.Spawn(d, by.Id, muzzle.ToNumerics(), v.ToNumerics(), damage, pierce);
                if (slot >= 0 && drawn is { } from) Fx.DrawnFrom(slot, from);
            }
        if (d.Backblast != null) Backblast(d, muzzle, dir, by);
        Color tint = GunModel.ColourOf(d.Tracer.Colour);
        Flashes.Muzzle(d.Feel, drawn ?? muzzle, dir, tint, 1f + stage * 0.3f, HeldBy(by));
        if (seen?.Gun != null) GunModel.Kick(seen.Gun, d);
        if (by == Game.Local) Game.Hands?.Recoil(GunFeel.Get(d.Feel), d.Shake * (1f + stage * 0.35f)); // (the view's kick)
        Sounds.Play(d, VoiceKind.Report, muzzle, (0.96f + 0.08f * _rng.Float()) * (1f - stage * 0.06f));
        Zone.Wildlife.Noise(muzzle, d.Noise * (1f + stage * 0.25f), dir, by);
    }

    /// <summary>Shots someone else fired: people, machines (tests).</summary>
    public int OthersFired;
    /// <summary>Someone else's shot, who fired it and where it left (tests: from the muzzle drawn).</summary>
    public Action<object, Vector3> OtherFired;

    /// <summary>
    /// Someone else's weapon goes off (a person, a robot's mount): the row's own shot, pellets,
    /// spread, speed, damage, flash and report, from their muzzle along their aim, plus their own
    /// unsteadiness (degrees). The shooter is the shots' source, looked past until a shot has struck something. Ammo is
    /// theirs to count. A strike row is a blow instead. Seen from the sleeper: the flash is sized for
    /// how far off it is, the gun in their hands (<paramref name="model"/>) kicks, and the report is
    /// loud. What it hits turns on the shooter; <paramref name="meant"/> is whom it was fired at (a sleeper, a creature, a person).
    /// </summary>
    public void FireFrom(WeaponDef d, Vector3 muzzle, Vector3 dir, float unsteady, object shooter, bool moving = false, GunModel.Built model = null, object meant = null)
    {
        if (d.Delivery == Delivery.Strike) { Swing(d, muzzle, dir, shooter); return; }
        dir = dir.LengthSquared() > 1e-6f ? dir.Normalized() : Vector3.Forward;
        float spread = (moving ? d.SpreadMoving : d.Spread) + MathF.Max(0f, unsteady);
        int count = d.Pellets?.Count ?? d.Swarm?.Count ?? 1;
        float wide = count > 1 ? d.Pellets?.Spread ?? 0f : 0f;
        OthersFired++;
        NpcRounds++;
        OtherFired?.Invoke(shooter, muzzle);
        Rng rounds = SpreadOf(shooter);
        // The flash, and the rounds as drawn, from where the drawn gun's muzzle is (the rounds leave from the sim's).
        Vector3? drawn = model != null && IsInstanceValid(model.Muzzle) && model.Muzzle.IsVisibleInTree() ? model.Muzzle.GlobalPosition : null;
        if (d.Cone != null)
        {
            ConeTick(d, muzzle, dir, shooter, rounds, drawn);
            Zone.Wildlife.Noise(muzzle, d.Noise, dir, shooter);
            return;
        }
        for (int p = 0; p < count; p++)
        {
            Vector3 v = Jitter(dir, spread + wide, rounds) * d.Speed;
            int slot = Pool.Spawn(d, SurfaceZone.IdOf(shooter), muzzle.ToNumerics(), v.ToNumerics(), d.Damage);
            if (slot < 0) continue;
            Pool.Shots[slot].LastHit = shooter;
            Pool.Shots[slot].Meant = meant;
            if (drawn is { } from) Fx.DrawnFrom(slot, from);
        }
        Vector3 flash = drawn ?? muzzle;
        float far = Game.Camera != null ? Game.Camera.GlobalPosition.DistanceTo(flash) : 0f;
        Flashes.Muzzle(d.Feel, flash, dir, GunModel.ColourOf(d.Tracer.Colour), ShotFx.SeenScale(far));
        if (model != null) GunModel.Kick(model, d);
        Sounds.Play(d, VoiceKind.Report, muzzle, 0.94f + 0.12f * _rng.Float());
        Zone.Wildlife.Noise(muzzle, d.Noise, dir, shooter);
    }

    /// <summary>Shots a structure's guns fired (tests).</summary>
    public int MountedFired;

    /// <summary>
    /// A structure's gun building its shot at its muzzle before it leaves (a row's lead: the plasma's glow and rising hum, the target's
    /// warning), <paramref name="share"/> of the build done; <paramref name="begun"/> on its first tick, when the hum starts. By whose it is (<paramref name="key"/>).
    /// </summary>
    public void Building(WeaponDef d, Vector3 muzzle, float share, object key, bool begun)
    {
        Color c = d.Tracer != null ? GunModel.ColourOf(d.Tracer.Colour) : ShotFx.BeamColour;
        Flashes.Build(key, muzzle, c, share, MathF.Max(0.2f, (d.Tracer?.Width ?? 0.1f) * 2f));
        if (begun) Sounds.Play(d, VoiceKind.Stage, muzzle);
    }

    /// <summary>
    /// A structure's gun goes off (its pilot's trigger, or a turret by itself: no pilot, so its kills are no one's): the row's shot from
    /// its muzzle along its barrel, carried at the structure's velocity, the pilot's shot (its source: it counts as theirs), its flash and report. It looks past
    /// its own gun's block alone (<paramref name="at"/>): any other block of its own structure in the way is hit as anyone's is (owner,
    /// 22 Dec: "Shots should hit any blocks in the way, ours included no exception"). Ammo is the structure's to count.
    /// </summary>
    public void FireMounted(WeaponDef d, Vector3 muzzle, Vector3 dir, Vector3 carry, Vessel from, Sleeper pilot, Int3? at = null)
    {
        Mount gun = from?.Bar.MountOf(at);
        int count = d.Pellets?.Count ?? 1;
        Rng rounds = pilot == null && from != null ? from.Turrets.Spread : SpreadOf(pilot);
        for (int p = 0; p < count; p++)
        {
            Vector3 v = Jitter(dir, d.Spread + (count > 1 ? d.Pellets.Spread : 0f), rounds) * d.Speed + carry;
            int slot = Pool.Spawn(d, SurfaceZone.IdOf(pilot), muzzle.ToNumerics(), v.ToNumerics(), d.Damage);
            if (slot >= 0) Pool.Shots[slot].LastHit = gun;
        }
        MountedFired++;
        Fired++;
        if (from != null)
        {
            // Its recoil: a push at the muzzle, back along the barrel (F58); and the view of whoever is aboard shakes by its kick.
            Zone.Physics.AddImpulseAt(from.Body, (-dir * d.Recoil).ToNumerics(), muzzle.ToNumerics(), ForceKind.Other);
            if (Game.Local?.Body is { } local && (local.Seated == from || local.Aboard == from)) Game.Hands?.Shake(Hands.KickShake(d.Recoil, from.Body.Mass));
        }
        Flashes.Muzzle(d.Feel, muzzle, dir, GunModel.ColourOf(d.Tracer.Colour), 1.6f);
        Sounds.Play(d, VoiceKind.Report, muzzle, 0.94f + 0.12f * _rng.Float());
        Zone.Wildlife.Noise(muzzle, d.Noise, dir, pilot);
    }

    /// <summary>
    /// A blow with a hand weapon (or bare hands) by anyone (a sleeper, a creature, a person: its source): whatever is first along
    /// the line from where it starts, within the row's reach, takes the row's damage as a shot of it would.
    /// </summary>
    public void Swing(WeaponDef d, Vector3 from, Vector3 dir, object attacker)
    {
        dir = dir.LengthSquared() > 1e-6f ? dir.Normalized() : Vector3.Forward;
        float reach = MathF.Max(0.5f, d.Reach);
        // Every swing whooshes, heavier and lower for a longer reach; one that lands thuds (Strike).
        Sounds.Play(CombatSound.Whoosh, from + dir * reach * 0.5f, (1.25f - 0.15f * reach) * (0.92f + 0.16f * _rng.Float()), -2f);
        ulong by = SurfaceZone.IdOf(attacker);
        if (!Sweep(from.ToNumerics(), (from + dir * reach).ToNumerics(), attacker, by, 1f, out ShotHit hit)) return;
        var blow = new Shot { Live = true, Def = d, Source = by, Pos = from.ToNumerics(), Vel = (dir * 6f).ToNumerics(), Damage = d.Damage, State = ShotState.Flying };
        Strike(ref blow, hit, d.Damage);
        Zone.Wildlife.Noise(from, d.Noise, dir, attacker);
    }

    /// <summary>A random direction within so many degrees of another, evenly over the cone, drawn from the shooter's stream.</summary>
    static Vector3 Jitter(Vector3 dir, float degrees, Rng rng)
    {
        if (degrees <= 0f) return dir;
        Vector3 side = MathF.Abs(dir.Y) > 0.95f ? Vector3.Right : Vector3.Up;
        Vector3 u = dir.Cross(side).Normalized(), w = dir.Cross(u);
        float a = Mathf.DegToRad(degrees) * MathF.Sqrt(rng.Float()), spin = rng.Float() * MathF.Tau;
        return (dir * MathF.Cos(a) + (u * MathF.Cos(spin) + w * MathF.Sin(spin)) * MathF.Sin(a)).Normalized();
    }

    // ---- The cone: a flame's wedge -----------------------------------------------------------------

    /// <summary>
    /// One tick of a cone fired by a source: everything living inside its wedge but the source, in reach and not behind a wall,
    /// takes the tick's damage and a burn timer, and a creature runs from it. Blocks take only what the row says (a flame:
    /// nothing on stone or steel). A few short licks of flame show it, harmless themselves, from the nozzle <paramref name="drawn"/> (if one is) onto the wedge by where each ends.
    /// </summary>
    void ConeTick(WeaponDef d, Vector3 origin, Vector3 dir, object source, Rng spread, Vector3? drawn)
    {
        ConePart cone = d.Cone;
        ulong by = SurfaceZone.IdOf(source);
        float cos = MathF.Cos(Mathf.DegToRad(cone.Angle));
        N.Vector3 o = origin.ToNumerics(), nd = dir.ToNumerics();
        WildlifePatch w = Zone.Wildlife;
        for (int si = 0; si < w.SimCount; si++)
        {
            WildSim sim = w.SimAt(si, out Vector3 so);
            List<Creature> list = sim.Creatures;
            for (int i = 0; i < list.Count; i++)
            {
                Creature c = list[i];
                if (c.Dead || c.Removed) continue;
                if (!BodyInWedge(c, so, o, nd, cos, cone.Range, out Vector3 centre)) continue;
                if (SolidBetween(origin, centre)) continue;
                if (c == source) continue;
                ConeHits++;
                Harm(c, d.Damage, centre, dir, source, kill: d.Kill);
                if (d.Dot != null)
                {
                    Effects.Add(c, d.Dot.PerSecond, d.Dot.Seconds, d.Class, d.Tags, by);
                    if (d.Dot.Flee > 0f) sim.Scare(c, origin - so, d.Dot.Flee);
                }
            }
        }
        foreach (Town t in Zone.Places.Towns)
        {
            foreach (Town.Person p in t.People)
            {
                if (p.Dead || p == source) continue;
                Vector3 at = t.World(p.Pos) + Vector3.Up;
                if (!ShotPool.InCone(o, nd, cos, cone.Range, at.ToNumerics()) || SolidBetween(origin, at)) continue;
                ConeHits++;
                PersonHits++;
                t.Hit(p, at, dir, 0.3f, Slice.Game.Game.EndOf(d.Kill));
                t.Struck(p, d.Damage, d.Class, source);
                Dealt?.Invoke(HitKind.Person, p, d.Damage);
            }
        }
        // A worm mass in the wedge catches.
        foreach (DeepSite s in w.Sites)
            foreach (WormMass m in s.Sim.Masses)
                if (!m.Dead && ShotPool.InCone(o, nd, cos, cone.Range, s.World(m.Middle).ToNumerics()) && !SolidBetween(origin, s.World(m.Middle) + m.Normal * 0.2f)) { WormMasses.Damage(s.Sim, m, d.Damage); MassHits++; }
        // Every sleeper in it but the one holding it.
        for (int si = 0; si < Game.Sleepers.Count; si++) // by index: a foreach over the interface boxes its enumerator every call
        {
            Sleeper s = Game.Sleepers[si];
            if (s == source || s.Suit.Dead || s.Body.Zone != Zone) continue;
            Vector3 chest = s.Body.WorldOn(1.1f);
            if (ShotPool.InCone(o, nd, cos, cone.Range, chest.ToNumerics()) && !SolidBetween(origin, chest)) HurtSleeper(s, new HitInfo(d.Damage, d.Class, d.Tags, by), origin);
        }
        // The look: short licks of flame thrown along the wedge.
        for (int k = 0; k < 4; k++)
        {
            Vector3 v = Jitter(dir, cone.Angle * 0.7f, spread) * d.Speed * (0.8f + 0.4f * spread.Float());
            int slot = Pool.Spawn(d, by, o, v.ToNumerics(), 0f);
            if (slot >= 0)
            {
                Pool.Shots[slot].Visual = true;
                Pool.Shots[slot].Life = d.Life * (0.8f + 0.4f * spread.Float());
                if (drawn is { } nozzle) Fx.DrawnFrom(slot, nozzle, Sweep(o, o + v.ToNumerics() * Pool.Shots[slot].Life, source, by, 0f, out ShotHit end) ? end.Distance : v.Length() * Pool.Shots[slot].Life);
            }
        }
    }

    /// <summary>A rocket's backblast: whatever stands behind the tube is hurt, by whoever fired it.</summary>
    void Backblast(WeaponDef d, Vector3 muzzle, Vector3 dir, Sleeper by)
    {
        BackblastPart b = d.Backblast;
        float cos = MathF.Cos(Mathf.DegToRad(b.Angle));
        Vector3 back = muzzle - dir * 0.6f;
        WildlifePatch w = Zone.Wildlife;
        for (int si = 0; si < w.SimCount; si++)
        {
            WildSim sim = w.SimAt(si, out Vector3 so);
            foreach (Creature c in sim.Creatures)
            {
                if (c.Dead || c.Removed) continue;
                if (BodyInWedge(c, so, back.ToNumerics(), (-dir).ToNumerics(), cos, b.Length, out Vector3 centre) && !SolidBetween(back, centre))
                    Harm(c, b.Damage, centre, -dir, by);
            }
        }
    }

    // ---- What a shot meets ----------------------------------------------------------------------

    public N.Vector3 Gravity(N.Vector3 at) => Zone.Physics.Zone.At(at);

    /// <summary>
    /// The nearest thing along a segment: the colliders of the world (ground, places, hulls, trees),
    /// the voxel ground where nothing is loaded, creatures' and people's hit spheres, and every sleeper (their own shot once it
    /// has left the muzzle). <paramref name="ignore"/> is looked past: a body, a vessel whole (what works from it, a view from it), or
    /// of a vessel only the gun it left (<see cref="Mount"/>), whose other blocks are met like any others.
    /// </summary>
    public bool Sweep(N.Vector3 from, N.Vector3 to, object ignore, ulong source, float age, out ShotHit hit) =>
        Sweep(from, to, ignore, source, age, ShieldsPassed.None, out hit);

    /// <summary>The same, letting a line through some shield bubbles (<see cref="Shields.Along"/>).</summary>
    public bool Sweep(N.Vector3 from, N.Vector3 to, object ignore, ulong source, float age, ShieldsPassed through, out ShotHit hit)
    {
        hit = default;
        ColumnsRead = 0;
        Vector3 a = from.ToGodot(), b = to.ToGodot();
        Vector3 seg = b - a;
        float len = seg.Length();
        if (len < 1e-5f) return false;
        Vector3 dir = seg / len;
        float best = len;
        var gun = ignore as Mount;
        Vessel own = gun?.Vessel ?? ignore as Vessel;
        bool found = SolidHit(a, dir, len, source, ref hit, skip: own);
        if (found) best = hit.Distance;
        if (gun != null && OwnHull(gun, a, b, age > 0f ? (float)GetPhysicsProcessDeltaTime() : 0f, out ShotHit ours) && ours.Distance < best)
        {
            best = ours.Distance;
            found = true;
            hit = ours;
        }
        // A force field that holds stops it (people and vessels pass; shots don't).
        if (ForceFields.Along(Zone, a, dir, best, out float fd, out Vector3 fn) is FieldHit met)
        {
            best = fd;
            found = true;
            hit = new ShotHit { Kind = HitKind.Field, Thing = met, Point = (a + dir * fd).ToNumerics(), Normal = fn.ToNumerics(), Distance = fd };
        }

        // A shield bubble it comes to from outside takes it: met a little clear of it, so what goes off there goes off outside.
        if (Zone.Shields.Along(from, dir.ToNumerics(), best, own, through, age > 0f ? (float)GetPhysicsProcessDeltaTime() : 0f, out Vessel shielded, out GalHack.Items.Bridge.ShieldBubble bubble, out float sd, out N.Vector3 sn))
        {
            best = sd;
            found = true;
            hit = new ShotHit { Kind = HitKind.Shield, Thing = shielded, CellX = bubble.Cell.X, CellY = bubble.Cell.Y, CellZ = bubble.Cell.Z, Point = (a + dir * sd).ToNumerics() + sn * 0.02f, Normal = sn, Distance = sd };
        }

        // A living creature or person (the dead aren't looked for: a shot passes through them); the one a pierce just went through is looked past.
        float offset = 0f;
        for (int k = 0; k < 6 && offset < best; k++)
        {
            if (!Zone.Look(a + dir * offset, dir, best - offset, Mask.Living, out LookHit body)) break;
            float bd = offset + body.Distance;
            if (body.Thing is Creature c && !c.Dead && c != ignore)
            {
                best = bd;
                found = true;
                hit = new ShotHit { Kind = HitKind.Creature, Thing = c, Point = body.Point.ToNumerics(), Normal = (-dir).ToNumerics(), Distance = bd, Through = 0.2f };
                break;
            }
            if (body.Thing is Town.Person p && !p.Dead && p != ignore)
            {
                best = bd;
                found = true;
                hit = new ShotHit { Kind = HitKind.Person, Thing = p, Point = body.Point.ToNumerics(), Normal = (-dir).ToNumerics(), Distance = bd, Through = 0.3f };
                break;
            }
            offset = body.Thing is Creature passed ? MathF.Max(bd + 0.05f, Exit(passed, a, dir) + 0.02f) : bd + 0.05f; // on from where the line leaves its body
        }
        // A den's worm mass in the way takes it (and catches alight).
        if (Zone.Wildlife.RaycastMass(a, dir, best, out float massAt, out _) is { } mass && massAt < best)
        {
            best = massAt;
            found = true;
            hit = new ShotHit { Kind = HitKind.Ground, Thing = mass, Point = (a + dir * massAt).ToNumerics(), Normal = (-dir).ToNumerics(), Distance = massAt };
        }

        if (SleeperAlong(a, dir, best, ignore, source, age, out Sleeper sleeper, out float md))
        {
            found = true;
            hit = new ShotHit { Kind = HitKind.Player, Thing = sleeper, Point = (a + dir * md).ToNumerics(), Normal = (-dir).ToNumerics(), Distance = md };
        }
        return found;
    }

    /// <summary>
    /// A gun's own structure along a line from <paramref name="a"/> to <paramref name="b"/>: the first of its blocks met but the gun's.
    /// A shot is carried at its structure's own speed, so over a tick (<paramref name="dt"/>) both move, and the line is laid in the
    /// structure's frame, each end where the structure stood then: laid across the hull standing still, a craft at speed would run its
    /// own fin into a shot that leaves clear of it.
    /// </summary>
    bool OwnHull(Mount gun, Vector3 a, Vector3 b, float dt, out ShotHit hit)
    {
        hit = default;
        Vessel v = gun.Vessel;
        if (!GodotObject.IsInstanceValid(v.Node) || v.Binding?.Collider is not CollisionObject3D) return false;
        Vector3 from = a;
        if (dt > 0f)
        {
            // Where the start of the line, fixed to the structure since the last tick, is now.
            Vector3 middle = v.Body.WorldPosition.ToGodot(), spin = v.Body.WorldAngularVelocity.ToGodot() * dt;
            Vector3 arm = a - middle + v.Body.WorldVelocity.ToGodot() * dt;
            from = middle + (spin.LengthSquared() > 1e-10f ? arm.Rotated(spin.Normalized(), spin.Length()) : arm);
        }
        GalHack.Structures.Structure s = v.Structure;
        float len = from.DistanceTo(b), at = 0f;
        if (len < 1e-4f) return false;
        Vector3 dir = (b - from) / len;
        var (min, max) = s.Bounds();
        Vector3 centre = v.ToWorld((min.ToVector3() + max.ToVector3()) * 0.5f * s.Grid.CellSize);
        float reach = (max.ToVector3() - min.ToVector3() + N.Vector3.One).Length() * 0.5f * s.Grid.CellSize;
        if (centre.DistanceTo(from + dir * Mathf.Clamp((centre - from).Dot(dir), 0f, len)) > reach) return false; // past it all
        // (Through the gun's own parts, and what else is in the way, a step past each: the world's own look meets the others.)
        for (int k = 0; k < 40 && at < len; k++)
        {
            if (!Zone.Look(from + dir * at, dir, len - at, Mask.Hulls, out LookHit look)) return false;
            at += look.Distance;
            if (look.Vessel == v && s.TryGetBlock(look.Cell, out Int3 block, out _) && block != gun.At)
            {
                hit = new ShotHit { Kind = HitKind.Block, Thing = v, CellX = look.Cell.X, CellY = look.Cell.Y, CellZ = look.Cell.Z, Point = look.Point.ToNumerics(), Normal = look.Normal.ToNumerics(), Distance = at / len * a.DistanceTo(b), Through = s.Grid.CellSize };
                return true;
            }
            at += 0.02f;
        }
        return false;
    }

    /// <summary>
    /// The solid part of a sweep: what stops a shot (<see cref="Mask.ShotStop"/>), by the zone's look (the creatures' and
    /// people's blockers passed: a shot meets their own hit spheres), then the voxel ground where colliders aren't loaded.
    /// </summary>
    bool SolidHit(Vector3 a, Vector3 dir, float len, ulong source, ref ShotHit hit, int ghosts = 0, Vessel skip = null)
    {
        // (A structure's own gun's shot meets its structure in its own frame, OwnHull; here the world, not the cabin it was fired from.)
        // Aboard, the cabin answers for the structure the sleeper firing is in (the look's rule).
        Vessel aboard = skip == null && Zone.Whose(source) is Sleeper by ? by.Body.Aboard : null;
        // (Its own structure is left out of the look, however many of its blocks the line goes through; parts with a collider of their own are passed below.)
        if (Zone.Look(a, dir, len, Mask.ShotStop, out LookHit look, aboard, skip?.Binding?.Collider as CollisionObject3D))
        {
            Vector3 point = look.Point, normal = look.Normal;
            float d = look.Distance;
            Vessel v = look.Vessel;
            if (v != null)
            {
                Int3 cell = look.Cell;
                // A block just taken away keeps its collider until the structure's shapes are rebuilt: nothing is
                // there, so the ray goes on through it (a mine dropping off a shot-away block lands on what is under it).
                if (!v.Structure.Has(cell) || v == skip)
                {
                    if (ghosts >= 4 || d + 0.02f >= len) return false;
                    if (!SolidHit(point + dir * 0.02f, dir, len - d - 0.02f, source, ref hit, ghosts + 1, skip)) return false;
                    hit.Distance += d + 0.02f;
                    return true;
                }
                hit = new ShotHit { Kind = HitKind.Block, Thing = v, CellX = cell.X, CellY = cell.Y, CellZ = cell.Z, Point = point.ToNumerics(), Normal = normal.ToNumerics(), Distance = d, Through = v.Structure.Grid.CellSize };
            }
            // (What it is, for its harm: the collider, else the body of a server-side one, a tree's, and the shape met.)
            else hit = new ShotHit { Kind = HitKind.Ground, Thing = (object)look.Collider ?? look.Rid, CellX = look.Shape, Point = point.ToNumerics(), Normal = normal.ToNumerics(), Distance = d };
            return true;
        }
        // No collider on the way: the voxel ground, where colliders may not be loaded (far off). A
        // cube's corner stands proud of the drawn ground, so where the drawn ground has its collider
        // under that point, the collider has had the say and the cube is only a corner.
        Vector3 end = a + dir * len;
        float groundA = Zone.Grounds.Natural(a.X, a.Z), groundEnd = Zone.Grounds.Natural(end.X, end.Z);
        bool high = MathF.Min(a.Y, end.Y) > MathF.Max(groundA, groundEnd) + 4f; // both its ends well up in the air
        if (high && (len <= TwoEnds || float.IsNegativeInfinity(groundA))) return false; // (no land in space)
        // Over the land and out past its collision, the ground is the height map's surface (the voxel ground there is that
        // surface in cells): walking the voxel grid instead built far chunks every tick for every round flying on (11 ms a tick).
        bool far = !Zone.Streamer.CollidesAt(end);
        if (a.Y > groundA && (far || high))
        {
            float at;
            if (len > TwoEnds) { if (!IntoLand(a, dir, len, a.Y - groundA, end.Y - groundEnd, out at)) return false; }
            else if (end.Y > groundEnd) return false;
            else at = len * (a.Y - groundA) / (a.Y - groundA - (end.Y - groundEnd));
            if (far)
            {
                hit = new ShotHit { Kind = HitKind.Ground, Point = (a + dir * at).ToNumerics(), Normal = System.Numerics.Vector3.UnitY, Distance = at };
                return true;
            }
            // (Its end is where the collision is, the land between isn't: the cells answer below, dug ground and all.)
        }
        var store = Zone.Planet.Terrain.Store;
        if (!store.Raycast(a.ToNumerics(), dir.ToNumerics(), len, out _, out TerrainDigging.Terrain.Int3 face, out float vd)) return false;
        float graze = Table.Rules.GroundGraze;
        Vector3 over = a + dir * vd + Vector3.Up * graze;
        if (!Zone.Query.Clear(over, over + Vector3.Down * (graze * 2f + 1f), Mask.ShotStop)) return false;
        var n = new Vector3(face.X, face.Y, face.Z);
        hit = new ShotHit { Kind = HitKind.Ground, Point = (a + dir * vd).ToNumerics(), Normal = (n.LengthSquared() > 0.5f ? n.Normalized() : -dir).ToNumerics(), Distance = vd };
        return true;
    }

    /// <summary>The first solid thing a shot of a structure's gun would meet this way: a structure (its own passed by), a place, a tree or the ground.</summary>
    public bool Stops(Vector3 from, Vector3 dir, float len, Vessel own, out ShotHit hit)
    {
        hit = default;
        ColumnsRead = 0;
        return SolidHit(from, dir, len, 0, ref hit, 0, own);
    }

    /// <summary>What stands between two points, said in words (tests: why a flame or an arc didn't reach).</summary>
    public string Probe(Vector3 a, Vector3 b)
    {
        Vector3 seg = b - a;
        float len = seg.Length();
        ShotHit h = default;
        if (len < 0.05f || !SolidHit(a, seg / len, len - 0.3f, 0, ref h)) return "clear";
        string what = Zone.Query.Ray(a, b, Mask.ShotStop, out QueryHit q) && q.Collider is Node n ? $"{n.Name} ({n.GetClass()}, layer {(n as CollisionObject3D)?.CollisionLayer})" : "voxel ground";
        return $"{h.Kind} at {h.Distance:F2} of {len:F2} m: {what}";
    }

    /// <summary>Is anything solid between two points (a flame doesn't go through walls)?</summary>
    bool SolidBetween(Vector3 a, Vector3 b)
    {
        Vector3 seg = b - a;
        float len = seg.Length();
        if (len < 0.05f) return false;
        ShotHit h = default;
        return SolidHit(a, seg / len, len - 0.3f, 0, ref h);
    }

    /// <summary>How far along a line (zone frame, unit direction) it leaves a creature's body: the furthest exit from its hit spheres.</summary>
    float Exit(Creature c, Vector3 from, Vector3 dir)
    {
        if (c.Rig == null) return 0f;
        Zone.Wildlife.SimOf(c, out Vector3 so);
        Vector3 o = from - so;
        float exit = 0f;
        for (int i = 0; i < c.Rig.HitCount; i++)
        {
            Vector4 s = c.Rig.Hits[i];
            Vector3 m = o - new Vector3(s.X, s.Y, s.Z);
            float b = m.Dot(dir), cc = m.Dot(m) - s.W * s.W, disc = b * b - cc;
            if (disc > 0f) exit = MathF.Max(exit, -b + MathF.Sqrt(disc));
        }
        return exit;
    }

    /// <summary>
    /// A shot's line against every sleeper's body in this world (a capsule from the knees to the eye), the nearest met: never
    /// <paramref name="ignore"/>, nor the sleeper who fired it while it is still leaving their muzzle (its first 0.12 s).
    /// </summary>
    bool SleeperAlong(Vector3 a, Vector3 dir, float reach, object ignore, ulong source, float age, out Sleeper met, out float distance)
    {
        met = null;
        distance = reach;
        for (int si = 0; si < Game.Sleepers.Count; si++) // by index: no enumerator boxed per shot per tick
        {
            Sleeper s = Game.Sleepers[si];
            Survivor b = s.Body;
            if (s == ignore || s.Id == source && age <= 0.12f || s.Suit.Dead || b.Seated != null || b.Zone != Zone) continue;
            Vector3 p = b.WorldFeet + b.WorldUp() * 0.3f, q = b.WorldMet();
            if (!SegmentNear(a, a + dir * reach, p, q, out float t, out float dist) || dist > Survivor.MetRound || t * reach >= distance) continue;
            distance = t * reach;
            met = s;
        }
        return met != null;
    }

    /// <summary>The closest approach of two segments: the share along the first, and the distance.</summary>
    static bool SegmentNear(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out float s, out float dist)
    {
        Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
        float a = d1.Dot(d1), e = d2.Dot(d2), f = d2.Dot(r);
        float t;
        if (a < 1e-8f) { s = 0f; t = Mathf.Clamp(f / Mathf.Max(e, 1e-8f), 0f, 1f); }
        else
        {
            float c = d1.Dot(r);
            float b = d1.Dot(d2), denom = a * e - b * b;
            s = denom > 1e-8f ? Mathf.Clamp((b * f - c * e) / denom, 0f, 1f) : 0f;
            t = (b * s + f) / Mathf.Max(e, 1e-8f);
            if (t < 0f) { t = 0f; s = Mathf.Clamp(-c / a, 0f, 1f); }
            else if (t > 1f) { t = 1f; s = Mathf.Clamp((b - c) / a, 0f, 1f); }
        }
        dist = (p1 + d1 * s).DistanceTo(p2 + d2 * t);
        return true;
    }

    // ---- Seekers ----------------------------------------------------------------------------------

    public bool Seek(Seek kind, N.Vector3 from, N.Vector3 dir, float range, float coneCos, ulong source, out object target)
    {
        target = null;
        Vector3 o = from.ToGodot(), d = dir.ToGodot();
        float best = kind == GalHack.Arms.Seek.Aim ? coneCos : range;
        WildlifePatch w = Zone.Wildlife;
        for (int si = 0; si < w.SimCount; si++)
        {
            WildSim sim = w.SimAt(si, out Vector3 so);
            List<Creature> list = sim.Creatures;
            for (int i = 0; i < list.Count; i++)
            {
                Creature c = list[i];
                if (c.Dead || c.Removed) continue;
                Vector3 to = Centre(c, so) - o;
                float dist = to.Length();
                if (dist > range || dist < 0.01f) continue;
                if (kind == GalHack.Arms.Seek.Aim)
                {
                    // What you aim near: the one closest to the line, inside the cone.
                    float cos = to.Dot(d) / dist;
                    if (cos > best) { best = cos; target = c; }
                }
                else if (dist < best) { best = dist; target = c; }
            }
        }
        return target != null;
    }

    public bool Where(object target, out N.Vector3 at)
    {
        at = default;
        if (target is Town.Person { Dead: false, Gone: false } p)
        {
            at = (p.Town.World(p.Pos) + Vector3.Up * 1.1f).ToNumerics();
            return true;
        }
        if (target is not Creature c || c.Dead || c.Removed) return false;
        Zone.Wildlife.SimOf(c, out Vector3 so);
        at = Centre(c, so).ToNumerics();
        return true;
    }

    /// <summary>
    /// How far a point is from a creature's body: the nearest of its hit spheres' surfaces (0 inside
    /// one), so a long neck or tail doesn't reach where the body isn't. Falls back to its middle.
    /// </summary>
    static float Gap(Creature c, Vector3 simOrigin, Vector3 p)
    {
        Rig rig = c.Rig;
        if (rig == null || rig.HitCount == 0) return MathF.Max(0f, p.DistanceTo(Centre(c, simOrigin)) - 0.4f);
        float best = float.MaxValue;
        for (int i = 0; i < rig.HitCount; i++)
        {
            Vector4 h = rig.Hits[i];
            best = MathF.Min(best, p.DistanceTo(new Vector3(h.X, h.Y, h.Z) + simOrigin) - h.W);
        }
        return MathF.Max(0f, best);
    }

    /// <summary>The share of a blast that reaches a creature: the most that comes to the near side of any of its hit spheres, so a head past a wall's end is no safer than its body would be.</summary>
    static float Reaching(BlastField blast, Creature c, Vector3 simOrigin)
    {
        Rig rig = c.Rig;
        if (rig == null || rig.HitCount == 0) return Near(blast, Centre(c, simOrigin), 0.4f);
        float best = 0f;
        for (int i = 0; i < rig.HitCount; i++)
        {
            Vector4 h = rig.Hits[i];
            best = MathF.Max(best, Near(blast, new Vector3(h.X, h.Y, h.Z) + simOrigin, h.W));
        }
        return best;
    }

    static float Near(BlastField blast, Vector3 middle, float radius)
    {
        N.Vector3 at = middle.ToNumerics(), to = blast.Centre - at;
        float gap = to.Length();
        return blast.Share(gap <= radius ? blast.Centre : at + to * (radius / gap));
    }

    /// <summary>Does any of a creature's hit spheres reach into a wedge? Gives the point of it that does (where the flame lands).</summary>
    static bool BodyInWedge(Creature c, Vector3 simOrigin, N.Vector3 o, N.Vector3 dir, float cos, float range, out Vector3 at)
    {
        Rig rig = c.Rig;
        if (rig == null || rig.HitCount == 0)
        {
            at = Centre(c, simOrigin);
            return ShotPool.InWedge(o, dir, cos, range, at.ToNumerics(), 0.4f);
        }
        for (int i = 0; i < rig.HitCount; i++)
        {
            Vector4 h = rig.Hits[i];
            at = new Vector3(h.X, h.Y, h.Z) + simOrigin;
            if (ShotPool.InWedge(o, dir, cos, range, at.ToNumerics(), h.W)) return true;
        }
        at = default;
        return false;
    }

    /// <summary>A creature's middle in the zone (its hit spheres' bounds).</summary>
    static Vector3 Centre(Creature c, Vector3 simOrigin) =>
        c.Rig != null ? c.Rig.BoundsCenter + simOrigin : c.Position + simOrigin + Vector3.Up * 0.5f;

    // ---- Harm -------------------------------------------------------------------------------------

    readonly (HitKind Kind, WeaponDef Def, Vector3 At)[] _recent = new (HitKind, WeaponDef, Vector3)[8];
    int _recentNext;

    /// <summary>The last few things shots struck, oldest first, in words (tests: what a missed shot met instead).</summary>
    public string Recent()
    {
        var parts = new List<string>();
        for (int i = 0; i < _recent.Length; i++)
        {
            var r = _recent[(_recentNext + i) % _recent.Length];
            if (r.Def != null) parts.Add($"{r.Def.Id} {r.Kind} at {r.At.DistanceTo(Game.Camera.GlobalPosition):F1} m");
        }
        return string.Join("; ", parts);
    }

    /// <summary>NPCs' rounds fired, and those of them that hit an ally or a bystander: anyone not of the side they were fired at (tests; owner: "they should try not to shoot each other").</summary>
    public static int NpcRounds, Strays;


    public void Strike(ref Shot s, in ShotHit hit, float damage)
    {
        WeaponDef d = s.Def;
        if (s.State != ShotState.Stuck)
        {
            _recent[_recentNext] = (hit.Kind, d, hit.Point.ToGodot());
            _recentNext = (_recentNext + 1) % _recent.Length;
        }
        Vector3 at = hit.Point.ToGodot(), n = hit.Normal.ToGodot();
        Vector3 dir = s.Vel.LengthSquared() > 1e-4f ? s.Vel.ToGodot().Normalized() : -n;
        bool tick = s.State == ShotState.Stuck;
        if (tick) DotTicks++;
        else Hits++;
        object shooter = Zone.Whose(s.Source); // (null: the world's, or gone)
        Sleeper by = shooter as Sleeper;
        if (!tick && by == null && s.Meant != null && hit.Kind is HitKind.Creature or HitKind.Person or HitKind.Player && !FireLine.SameSide(s.Meant, hit.Thing))
            Strays++;
        switch (hit.Kind)
        {
            case HitKind.Creature:
                var c = (Creature)hit.Thing;
                Harm(c, damage * Zone.Wildlife.HitScale(c, at), at, dir, shooter, quiet: tick, kill: d.Kill);
                if (!tick && d.Dot != null && d.Stick == null) Effects.Add(c, d.Dot.PerSecond, d.Dot.Seconds, d.Class, d.Tags, s.Source);
                if (!tick) Confirm(by, c.Dead);
                break;
            case HitKind.Person:
                var p = (Town.Person)hit.Thing;
                p.Town.Hit(p, at, dir, 0.3f, Slice.Game.Game.EndOf(d.Kill));
                p.Town.Struck(p, damage, d.Class, shooter);
                PersonHits++;
                Dealt?.Invoke(HitKind.Person, p, damage);
                if (!tick) Flashes.Impact(at, n, ImpactKind.Creature);
                if (!tick) Confirm(by, p.Dead);
                break;
            case HitKind.Player:
                HurtSleeper((Sleeper)hit.Thing, new HitInfo(damage, d.Class, d.Tags, s.Source), at - dir * 10f); // marked on the side it came from
                break;
            case HitKind.Block:
                var v = (Vessel)hit.Thing;
                float block = damage * d.Blocks;
                if (block > 0f && GodotObject.IsInstanceValid(v.Node))
                {
                    v.Hits.Shot(new Int3(hit.CellX, hit.CellY, hit.CellZ), hit.Point, hit.Normal, block, TypeOf(d.Class));
                    if (!tick && d.Recoil > 0f) Zone.Physics.AddImpulseAt(v.Body, (dir * d.Recoil).ToNumerics(), hit.Point, ForceKind.Other); // its round's push lands where it hits
                    BlockHits++;
                    Dealt?.Invoke(HitKind.Block, v, block);
                }
                if (!tick) Flashes.Impact(at, n, ImpactKind.Block, v.Drawn);
                break;
            case HitKind.Field:
                var (fv, ff) = (FieldHit)hit.Thing;
                ForceFields.Hit(fv, ff, damage * d.Blocks);
                if (!tick) Flashes.Impact(at, n, ImpactKind.Nothing);
                break;
            case HitKind.Shield:
                var sv = (Vessel)hit.Thing;
                float whole = damage * d.Blocks;
                if (whole > 0f && sv.Power.BubbleAt(new Int3(hit.CellX, hit.CellY, hit.CellZ)) is { } shell)
                {
                    Ovaloid stood = Shields.At(sv, shell);
                    s.Damage = damage * sv.Hits.Absorb(shell, whole, hit.Point) / whole;
                    if (shell.Fried && d.Blast != null) _burstBy = (true, s.Id, stood); // (the blast it goes off with next still stops at it)
                    BlockHits++;
                    Dealt?.Invoke(HitKind.Block, sv, whole);
                }
                else s.Damage = 0f;
                if (!tick) Flashes.Impact(at, n, ImpactKind.Nothing);
                break;
            default:
                if (hit.Thing is WormMass wm)
                {
                    HurtMass(wm, damage);
                    if (!tick) Flashes.Impact(at, n, ImpactKind.Creature);
                    if (!tick) Confirm(by, wm.Dead);
                    break;
                }
                GroundHits++;
                HarmWorld(hit, at, n, dir, damage * d.Blocks);
                if (!tick) Flashes.Impact(at, n, ImpactKind.Ground);
                break;
        }
        if (tick) return;
        // Where it landed is heard too, a little way: those it lands by take it as a shot at them.
        Zone.Wildlife.Noise(at, MathF.Min(d.Noise, ImpactHeard), default, shooter);
        // What it struck, heard: a blow thuds, a round into anything living slaps, the rest is the row's own impact.
        float pitch = 0.9f + 0.2f * _rng.Float();
        bool living = hit.Kind is HitKind.Creature or HitKind.Person or HitKind.Player || hit.Thing is WormMass;
        if (d.Delivery == Delivery.Strike) Sounds.Play(CombatSound.Blow, at, pitch, 2f);
        else if (living) Sounds.Play(CombatSound.Flesh, at, pitch, 2f);
        else Sounds.Play(d, VoiceKind.Impact, at, pitch, -6f);
    }

    /// <summary>How far where a shot lands is heard at most, m.</summary>
    const float ImpactHeard = 30f;

    /// <summary>The local sleeper's own hits and kills confirmed (tests).</summary>
    public int Confirms, Kills;

    /// <summary>A sleeper's hit landed (none: nobody's): to the local sleeper, the view's ring at the reticle (another for a kill) and a thud heard at any distance.</summary>
    public void Confirm(Sleeper by, bool kill)
    {
        if (by != Game.Local) return;
        Confirms++;
        if (kill) Kills++;
        Game.Visor?.Hit(kill);
        Sounds.Confirm(kill);
    }

    // ---- Shots going past ---------------------------------------------------------------------------

    /// <summary>How close a shot passes the sleeper's head to be heard going by, m.</summary>
    public const float PassRadius = 3f;
    /// <summary>Shots heard going past the sleeper (tests).</summary>
    public int NearMisses;
    int[] _passed;

    /// <summary>
    /// After every step: a shot someone else fired that is at its nearest to the local sleeper's head now (the view's ear),
    /// and close, is heard going by where it passes: a round cracks, anything slower (an arrow, a
    /// bolt of energy) whizzes. Once a shot.
    /// </summary>
    void Passing(float dt)
    {
        N.Vector3 eye = Game.Camera.GlobalPosition.ToNumerics();
        Shot[] shots = Pool.Shots;
        for (int i = 0; i < shots.Length; i++)
        {
            ref Shot s = ref shots[i];
            if (!s.Live || s.Source == Game.Local.Id || s.Visual || s.State != ShotState.Flying || _passed[i] == s.Id) continue;
            N.Vector3 step = s.Vel * dt;
            float len2 = step.LengthSquared();
            if (len2 < 1e-4f || s.Age * s.Speed < 4f) continue; // barely moving, or still at a muzzle beside you
            N.Vector3 from = s.Pos - step;
            float t = N.Vector3.Dot(eye - from, step) / len2;
            if (t <= 0f || t >= 1f) continue; // still coming, or long gone
            N.Vector3 near = from + step * t;
            if (N.Vector3.Distance(near, eye) > PassRadius) continue;
            _passed[i] = s.Id;
            NearMisses++;
            bool round = s.Def.Class != DamageClass.Energy && !GunVoice.Strung(s.Def) && s.Speed > 60f;
            Sounds.Play(round ? CombatSound.Crack : CombatSound.Whiz, near.ToGodot(), 0.9f + 0.2f * _rng.Float(), 0f);
        }
    }

    /// <summary>Blows and burns dealt to worm masses (tests).</summary>
    public int MassHits;

    /// <summary>A worm mass takes harm, in whichever place's sim it lies: it catches and burns until it's gone.</summary>
    public void HurtMass(WormMass m, float amount)
    {
        foreach (DeepSite s in Zone.Wildlife.Sites)
            if (s.Sim.Masses.Contains(m)) { WormMasses.Damage(s.Sim, m, amount); MassHits++; return; }
    }

    /// <summary>Harm to a creature, in whichever sim it lives: wildlife's damage (it turns on its source, who is credited with a kill), its blood and its cry.</summary>
    void Harm(Creature c, float amount, Vector3 at, Vector3 dir, object source, bool quiet = false, KillEffect kill = KillEffect.Normal)
    {
        if (amount <= 0f) return;
        c.End = Slice.Game.Game.EndOf(kill);
        Zone.Wildlife.Damage(c, amount, source);
        CreatureHits++;
        Dealt?.Invoke(HitKind.Creature, c, amount);
        if (!quiet) Game.CreatureStruck(Zone, c, at, dir);
    }

    static DamageType TypeOf(DamageClass c) => c switch
    {
        DamageClass.Explosive => DamageType.Explosive,
        DamageClass.Energy => DamageType.Energy,
        _ => DamageType.Kinetic,
    };

    /// <summary>
    /// A weapon's harm that reaches a sleeper, from where it came. Self-harm (their own blast, bounce or arc) and friendly fire
    /// (another sleeper's) are weapons.json's settings, compared once here: the source sleeper with the one hit (T4.1 makes this
    /// the claims' compare). This is where a personal shield will sit: it takes the hit first unless
    /// <see cref="HitInfo.PassesShield"/> (flame, gas and radiation go straight to health).
    /// </summary>
    public void HurtSleeper(Sleeper s, in HitInfo hit, Vector3 from)
    {
        if (hit.Source == s.Id && !Table.Rules.SelfHarm) return;
        if (hit.Source != s.Id && Zone.Whose(hit.Source) is Sleeper && !Table.Rules.FriendlyFire) return;
        if (s.Suit.Dead || hit.Amount <= 0f) return;
        double max = s.Suit.Sim.Data.Vitals.Health.Max;
        var kind = (hit.Tags & HarmTags.Fire) != 0 ? SurvivalVitals.Model.DamageKind.Heat : SurvivalVitals.Model.DamageKind.Hit;
        double lost = s.Hurt(hit.Amount / 100.0 * max, kind, from);
        PlayerHits++;
        PlayerDamage += (float)lost;
        Dealt?.Invoke(HitKind.Player, s, hit.Amount);
    }

    /// <summary>A blast round whose strike burst a bubble, and that bubble as it stood: its own blast, which follows, harms nothing inside it.</summary>
    (bool Set, int Shot, Ovaloid Stood) _burstBy;

    public void Blast(ref Shot s, N.Vector3 at, N.Vector3 normal, BlastPart blast)
    {
        Blasts++;
        int caught = 0, killed = 0;
        object shooter = Zone.Whose(s.Source);
        Ovaloid? burst = _burstBy.Set && _burstBy.Shot == s.Id ? _burstBy.Stood : null;
        _burstBy = default;
        BlastField reaches = Zone.Blast(at, blast.Radius, blast.Damage * blast.Blocks, burst: burst); // (as what stands in its way leaves it)
        if (s.State == ShotState.Armed) Trips++;
        Vector3 p = at.ToGodot(), n = normal.ToGodot();
        float r = blast.Radius;
        WildlifePatch w = Zone.Wildlife;
        for (int si = 0; si < w.SimCount; si++)
        {
            WildSim sim = w.SimAt(si, out Vector3 so);
            List<Creature> list = sim.Creatures;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                Creature c = list[i];
                if (c.Dead || c.Removed) continue;
                Vector3 centre = Centre(c, so);
                float d = Gap(c, so, p);
                if (d < r && Reaching(reaches, c, so) is > 0f and var share)
                {
                    Harm(c, blast.Damage * share, centre, (centre - p).Normalized(), shooter, kill: s.Def.Kill);
                    c.HitHeavy = MathF.Max(c.HitHeavy, 1f - d / r); // a blast staggers
                    caught++;
                    if (c.Dead) killed++;
                }
            }
        }
        for (int si = 0; si < Game.Sleepers.Count; si++) // by index: no enumerator boxed
        {
            Sleeper sl = Game.Sleepers[si];
            Vector3 middle = sl.Body.WorldOn(1f);
            float pd = p.DistanceTo(middle);
            if (sl.Body.Zone == Zone && pd < r) HurtSleeper(sl, new HitInfo(blast.Damage * reaches.Share(middle.ToNumerics()), DamageClass.Explosive, s.Def.Tags | HarmTags.Force, s.Source), p);
        }
        bool hulls = false;
        foreach (Vessel v in Zone.Vessels)
        {
            if (!GodotObject.IsInstanceValid(v.Node)) continue;
            ForceFields.Blast(v, reaches);
            float gap = v.DistanceFromHull(v.Body.FromWorld(at), r, out N.Vector3 near);
            if (gap >= r) continue;
            // Its round's push, by the blast's falloff, at the hull nearest it and away from it (on the hull, into its face).
            N.Vector3 nearWorld = v.Body.WorldPoint(near), away = gap > 1e-3f ? N.Vector3.Normalize(nearWorld - at) : -normal;
            float push = gap > 1e-3f ? reaches.Share(nearWorld - away * MathF.Min(gap, 0.05f)) : 1f; // (just off its face, on the blast's side)
            if (s.Def.Recoil > 0f && push > 0f) Zone.Physics.AddImpulseAt(v.Body, away * s.Def.Recoil * push, nearWorld, ForceKind.Other);
            hulls = true;
            if (!v.Hits.Blast(reaches)) continue;
            BlockHits++;
            Dealt?.Invoke(HitKind.Block, v, blast.Damage * blast.Blocks);
        }
        foreach (Town t in Zone.Places.Towns)
        {
            foreach (Town.Person person in t.People)
            {
                if (person.Dead) continue;
                if (reaches.Share((t.World(person.Pos) + Vector3.Up).ToNumerics()) is > 0f and var share) { t.Hit(person, t.World(person.Pos) + Vector3.Up, (t.World(person.Pos) - p).Normalized(), share, Slice.Game.Game.EndOf(s.Def.Kill)); t.Struck(person, blast.Damage * share, DamageClass.Explosive, shooter); PersonHits++; caught++; if (person.Dead) killed++; }
            }
        }
        BlastWorld(p, reaches, hulls);
        if (caught > 0) Confirm(shooter as Sleeper, killed > 0);
        Fx.Blast(p, r * 0.55f);
        Flashes.Impact(p, n, ImpactKind.Ground);
        Zone.Dust.Puff(p, Zone.Grit(p), 1.4f);
        Sounds.Play(s.Def, VoiceKind.Impact, p);
        Zone.Wildlife.Noise(p, 150f, default, shooter);
        if (Zone == Game.Drawn) Game.Hands?.Shake(Mathf.Clamp(1f - Game.Camera.GlobalPosition.DistanceTo(p) / 40f, 0f, 0.8f)); // (the view's, in the world it draws)
    }

    // ---- Holding on: stuck worms, set mines ---------------------------------------------------------

    public bool Hold(in ShotHit hit, out Anchor a)
    {
        a = default;
        switch (hit.Kind)
        {
            case HitKind.Ground:
                a = new Anchor { Kind = HitKind.Ground, Local = hit.Point, LocalNormal = hit.Normal };
                return true;
            case HitKind.Block:
                var v = (Vessel)hit.Thing;
                a = new Anchor
                {
                    Kind = HitKind.Block, Thing = v, CellX = hit.CellX, CellY = hit.CellY, CellZ = hit.CellZ,
                    Local = v.Body.FromWorld(hit.Point), LocalNormal = GalHack.Physics.MathX.Unrotate(v.Body.WorldRotation, hit.Normal),
                };
                return true;
            case HitKind.Creature:
                var c = (Creature)hit.Thing;
                Zone.Wildlife.SimOf(c, out Vector3 so);
                var turn = N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitY, -c.Yaw);
                a = new Anchor
                {
                    Kind = HitKind.Creature, Thing = c, Local = N.Vector3.Transform(hit.Point - (c.Position + so).ToNumerics(), turn),
                    LocalNormal = N.Vector3.Transform(hit.Normal, turn),
                };
                return true;
            default:
                return false;
        }
    }

    public bool Held(in Anchor a, bool verify, out N.Vector3 at, out N.Vector3 normal)
    {
        at = a.Local;
        normal = a.LocalNormal;
        switch (a.Kind)
        {
            case HitKind.Ground:
                return !verify || GroundUnder(a.Local.ToGodot(), a.LocalNormal.ToGodot());
            case HitKind.Block:
                var v = (Vessel)a.Thing;
                if (!GodotObject.IsInstanceValid(v.Node) || !Zone.Vessels.Contains(v) || !v.Structure.Has(new Int3(a.CellX, a.CellY, a.CellZ))) return false;
                at = v.Body.WorldPoint(a.Local);
                normal = GalHack.Physics.MathX.Rotate(v.Body.WorldRotation, a.LocalNormal);
                return true;
            case HitKind.Creature:
                var c = (Creature)a.Thing;
                if (c.Dead || c.Removed) return false;
                Zone.Wildlife.SimOf(c, out Vector3 so);
                var turn = N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitY, c.Yaw);
                at = (c.Position + so).ToNumerics() + N.Vector3.Transform(a.Local, turn);
                normal = N.Vector3.Transform(a.LocalNormal, turn);
                return true;
        }
        return false;
    }

    /// <summary>Is there still ground under a point on it: a collider just behind its face, or solid voxels where none is loaded?</summary>
    // A contact probe (Director, 6 Dec, T2.3 slice 3): the collider stays on physics; the voxels behind it are the Ground service's (none in space).
    bool GroundUnder(Vector3 at, Vector3 normal)
    {
        if (!Zone.Query.Clear(at + normal * 0.2f, at - normal * 0.35f, Mask.ShotStop)) return true;
        foreach (float depth in Depths)
            if (Zone.Grounds.Material(at - normal * depth) != TerrainDigging.Terrain.CellMaterial.Air) return true;
        return false;
    }

    static readonly float[] Depths = { 0.3f, 0.8f };

    /// <summary>Anything that trips a mine: a living creature or a sleeper within the radius, or a structure moving past (never the one it is on).</summary>
    public bool Near(N.Vector3 at, float radius, object exclude)
    {
        Vector3 p = at.ToGodot();
        WildlifePatch w = Zone.Wildlife;
        for (int si = 0; si < w.SimCount; si++)
        {
            WildSim sim = w.SimAt(si, out Vector3 so);
            List<Creature> list = sim.Creatures;
            for (int i = 0; i < list.Count; i++)
            {
                Creature c = list[i];
                if (c.Dead || c.Removed) continue;
                if (Gap(c, so, p) < radius) return true;
            }
        }
        for (int si = 0; si < Game.Sleepers.Count; si++) // by index: no enumerator boxed
        {
            Sleeper s = Game.Sleepers[si];
            if (!s.Suit.Dead && s.Body.Zone == Zone && SegmentNear(p, p, s.Body.WorldFeet, s.Body.WorldMet(), out _, out float pd) && pd < radius) return true;
        }
        foreach (Vessel v in Zone.Vessels)
        {
            if (v == exclude || v.IsBase || v.Body.WorldVelocity.LengthSquared() < 1f) continue;
            if (v.DistanceFromHull(v.Body.FromWorld(at), radius) < radius) return true;
        }
        return false;
    }

    /// <summary>An arc's next jump: the nearest living thing in reach not yet struck, any sleeper included if nearest (the one who fired it too: self-harm). Wet ones are reached from further.</summary>
    public bool Nearest(N.Vector3 at, float range, float wetReach, object[] done, int count, out object target, out ShotHit hit)
    {
        target = null;
        hit = default;
        Vector3 p = at.ToGodot();
        float wet = Wetness();
        float reach = range * (1f + wet * wetReach);
        float best = reach;
        Vector3 bestAt = default;
        WildlifePatch w = Zone.Wildlife;
        for (int si = 0; si < w.SimCount; si++)
        {
            WildSim sim = w.SimAt(si, out Vector3 so);
            List<Creature> list = sim.Creatures;
            for (int i = 0; i < list.Count; i++)
            {
                Creature c = list[i];
                if (c.Dead || c.Removed || Array.IndexOf(done, c, 0, count) >= 0) continue;
                Vector3 centre = Centre(c, so);
                float d = p.DistanceTo(centre);
                if (d < best && !SolidBetween(p, centre)) { best = d; target = c; bestAt = centre; }
            }
        }
        for (int si = 0; si < Game.Sleepers.Count; si++) // by index: no enumerator boxed
        {
            Sleeper s = Game.Sleepers[si];
            if (Array.IndexOf(done, s, 0, count) >= 0 || s.Suit.Dead || s.Body.Zone != Zone) continue;
            Vector3 chest = s.Body.WorldOn(1.1f);
            float d = p.DistanceTo(chest);
            if (d < best && !SolidBetween(p, chest)) { best = d; target = s; bestAt = chest; }
        }
        if (target == null) return false;
        hit = new ShotHit
        {
            Kind = target is Sleeper ? HitKind.Player : HitKind.Creature, Thing = target, Point = bestAt.ToNumerics(),
            Normal = (p - bestAt).Normalized().ToNumerics(), Distance = best,
        };
        return true;
    }

    /// <summary>How wet things are here, 0..1: rain falling and the ground's wetness (lightning reaches further).</summary>
    float Wetness() => Mathf.Clamp(Zone.Weather.Sim.Ground.Wetness, 0f, 1f);

    public void Saw(ShotNote note, ref Shot s, N.Vector3 at, N.Vector3 other)
    {
        Vector3 p = at.ToGodot();
        switch (note)
        {
            case ShotNote.Bounced:
                Bounces++;
                Sounds.Play(s.Def, VoiceKind.Impact, p, 1.5f, -12f);
                break;
            case ShotNote.Stuck:
                Sticks++;
                Sounds.Play(s.Def, VoiceKind.Impact, p, 0.8f, -6f);
                break;
            case ShotNote.Placed:
                Placements++;
                Sounds.Play(s.Def, VoiceKind.Mechanism, p, 1.4f, -6f);
                break;
            case ShotNote.Released:
                Releases++;
                break;
            case ShotNote.Arc:
                ArcJumps++;
                Fx.Arc(p, other.ToGodot(), Game.Camera?.GlobalPosition ?? p + Vector3.Up);
                break;
            case ShotNote.Tick:
                if (s.Anchor.Kind == HitKind.Creature && s.Anchor.Thing is Creature c) Zone.Blood.Pop(p, c.Species.Blood, 3);
                break;
        }
    }

    // ---- Timed effects ----------------------------------------------------------------------------

    public bool Alive(object target) => target switch
    {
        Creature c => !c.Dead && !c.Removed,
        Sleeper s => !s.Suit.Dead,
        _ => false,
    };

    public void Harm(object target, in HitInfo hit)
    {
        DotTicks++;
        if (target is Creature c)
        {
            Zone.Wildlife.SimOf(c, out Vector3 so);
            Harm(c, hit.Amount, Centre(c, so), Vector3.Down, Zone.Whose(hit.Source), quiet: true);
        }
        else if (target is Sleeper s) HurtSleeper(s, hit, s.Body.WorldEye());
    }

    /// <summary>Everything in flight, stuck or set is gone (a new world).</summary>
    public void Clear()
    {
        Pool.Clear();
        Effects.Clear();
    }
}
