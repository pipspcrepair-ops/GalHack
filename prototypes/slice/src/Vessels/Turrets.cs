using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Arms;
using Slice.Places;
using Slice.Player;
using Slice.Surface;
using Wildlife;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Vessels;

/// <summary>
/// A structure's turrets aiming and firing by themselves (F58 slice 3; a gunner's hand comes with F40). Each, while powered, on and
/// whole, takes the closest hostile in its reach that it can point at clear of its own structure and see (owner, 2 Dec), turns onto it
/// at its own rate, never at once (owner, 14 Dec), leads it, and fires down the one shot path (<see cref="StructureBar.Shoot"/>), its
/// shots no one's, so its kills earn nothing. It holds its fire while anything else stands first in its line, and for a round that bursts, while a sleeper
/// or the structure itself is inside the burst. One killed or gone, it looks for the next at once.
/// A seated gunner (F40) takes a turret group, a type of turret picked on the bar (<see cref="StructureBar.Holds"/>): its turrets
/// turn at their own rate onto the gunner's mark and fire on their trigger, the shots the gunner's, so the kills are theirs (DESIGN.md
/// 11); their AI stands down while the group is held, and takes over again once it isn't, or the gunner stands up.
/// </summary>
public sealed class Turrets
{
    /// <summary>How often a turret looks round for the closest and checks it still sees its own, s.</summary>
    const float LookEvery = 0.25f;
    /// <summary>How its turn eases onto its mark: the share of what is left it takes a second, up to its own rate.</summary>
    const float Ease = 8f;
    /// <summary>How near its mark its barrels are when it fires, radians.</summary>
    const float OnMark = 0.02f;
    /// <summary>How many of the closest it tries for a clear line at one look.</summary>
    const int Tries = 6;

    sealed class Gunner
    {
        public object Target;
        public float LookIn;
        /// <summary>How long its gun is still looked after with nothing to fire at, s.</summary>
        public float Rest;
        /// <summary>Its target's middle when last looked at, and how it moves (smoothed), world.</summary>
        public Vector3 At, Moves;
        /// <summary>From the point it turns on to where its shots are to meet it, world.</summary>
        public Vector3 Onto;
        public bool Moving;
        /// <summary>Turning the long way round: the short way is shut by its own structure.</summary>
        public bool Round;
    }

    readonly Vessel _v;
    readonly Dictionary<Int3, Gunner> _gunners = new();
    /// <summary>Its turrets and their rows, read again when the build changes.</summary>
    readonly List<(Int3 At, WeaponDef Row)> _turrets = new();
    int _version = -1;
    readonly List<(object Who, Vector3 At, float Far)> _hostile = new();

    /// <summary>Its turrets' spread, a stream of their own.</summary>
    public Rng Spread { get; } = Rng.For(0, "turrets");

    public Turrets(Vessel v) => _v = v;

    /// <summary>The gunner's hand for the next tick: who, the point they aim at (world), and their trigger.</summary>
    (Slice.Player.Sleeper By, Vector3 Mark, bool Held, bool Pressed)? _hand;

    /// <summary>
    /// A seated gunner's hand this tick (<see cref="Slice.Game.Game"/>, after the physics): what the next tick turns their groups onto
    /// and fires. Given each tick they hold the role; once it isn't, their groups are the AI's again.
    /// </summary>
    public void Man(Slice.Player.Sleeper by, Vector3 mark, bool held, bool pressed) => _hand = (by, mark, held, pressed);

    /// <summary>What the turret anchored here is after, or null.</summary>
    public object TargetOf(Int3 at) => _gunners.GetValueOrDefault(at)?.Target;

    public void Tick(float dt, ArmsHost arms)
    {
        var hand = _hand;
        _hand = null;
        if (dt <= 0f || arms == null || !_v.IsPlayers || !_v.Powered) { _gunners.Clear(); return; }
        Structure s = _v.Structure;
        if (_version != s.Version)
        {
            _version = s.Version;
            _turrets.Clear();
            foreach (var (at, b) in s.Devices())
                if (s.TypeOf(b).Function == "turret" && _v.Zone.Data.Mounts.OfItem(s.TypeOf(b).Id) is WeaponDef row) _turrets.Add((at, row));
            foreach (Int3 gone in _gunners.Keys.Where(k => !_turrets.Any(t => t.At == k)).ToList()) _gunners.Remove(gone);
        }
        bool listed = false;
        foreach (var (at, def) in _turrets)
        {
            if (!s.TryGet(at, out Block b) || b.Off || b.Broken || Aiming.Of(s.LookOf(b)) is not Aiming aim) { _gunners.Remove(at); continue; }
            if (!_gunners.TryGetValue(at, out Gunner g)) _gunners[at] = g = new Gunner { LookIn = LookEvery * (_gunners.Count % 4) / 4f };
            Vector3 from = _v.ToWorld(s.PointOf(at, b, aim.Pitch.Pivot) * s.Grid.CellSize);
            if (hand is { } h && _v.Bar.Holds(s.TypeOf(b)))
            {
                // The gunner's: onto their mark at its own rate, as far as it can point, and their trigger; its shots theirs. Along its
                // barrels till it is on the mark (a shot goes where the gun points, not where it is wanted).
                (g.Target, g.Moving, g.Rest) = (null, false, 0f);
                var (wantYaw, wantPitch) = Arcs.Angles(s, b, aim, Local(h.Mark - from));
                // A mark its own structure hides from it: it holds where it is (its barrels can't point there, and going round won't help).
                float upTo = Math.Clamp(wantPitch, aim.Least, aim.Most);
                bool on = Arcs.Clear(s, at, wantYaw, upTo) && Turn(g, at, aim, wantYaw, upTo, Mathf.DegToRad(def.Turn), dt) && upTo == wantPitch;
                _v.Bar.Shoot(at, h.By, arms, dt, h.Held, h.Pressed, on ? h.Mark : null);
                continue;
            }
            bool there = g.Target != null && Stands(g.Target, arms, out _);
            if ((g.LookIn -= dt) <= 0f || g.Target != null && !there)
            {
                g.LookIn = LookEvery;
                if (!listed) { List(arms); listed = true; }
                Look(g, at, b, aim, def, from, arms);
            }
            bool held = g.Target != null && Follow(g, at, b, aim, def, from, arms, dt) && Clear(g.Target, def, from, g.At, arms);
            // Its trigger is its own only while it has something to shoot at, and till its magazine is full again after.
            if (held) g.Rest = def.Reload + 1f;
            else if (g.Target == null && (g.Rest -= dt) <= 0f) continue;
            _v.Bar.Shoot(at, null, arms, dt, held, held, from + g.Onto); // (pressed too: an empty gun loads on a pull)
        }
    }

    // ---- Whom ------------------------------------------------------------------------------------

    /// <summary>
    /// Is a creature hostile to sleepers: a Husk, one of a hostile band's grown people, or any creature after a sleeper (chasing, or in
    /// its attack)? Wildlife that keeps to itself isn't, nor what a town keeps.
    /// </summary>
    public static bool Hostile(Creature c)
    {
        if (c.Dead || c.Removed) return false;
        if (c.Species.Husk) return true;
        if (c.Herd?.Party is { Leaning: Leaning.Hostile } && c.Species.Figure?.Stage is not (LifeStage.Child or LifeStage.Elder)) return true;
        return c.Attacking && SleeperTarget.Of(c.AttackTarget) != null || c.State is CState.Chase or CState.Stalk && SleeperTarget.Of(c.Chased ?? c.ProvokedBy) != null;
    }

    static bool Stands(object who, ArmsHost arms, out Vector3 at)
    {
        bool there = arms.Where(who, out N.Vector3 p) && (who is not Creature c || Hostile(c)) && (who is not Town.Person q || q.Town.Hostile(q));
        at = p.ToGodot();
        return there;
    }

    /// <summary>Everyone hostile in its world.</summary>
    void List(ArmsHost arms)
    {
        _hostile.Clear();
        void Add(object who) { if (Stands(who, arms, out Vector3 at)) _hostile.Add((who, at, 0f)); }
        WildlifePatch w = _v.Zone.Wildlife;
        for (int i = 0; i < w.SimCount; i++)
            foreach (Creature c in w.SimAt(i, out _).Creatures) Add(c);
        foreach (Town t in _v.Zone.Places.Towns)
            foreach (Town.Person p in t.People) Add(p);
    }

    /// <summary>Takes the closest hostile in reach that it can point at and see, or none.</summary>
    void Look(Gunner g, Int3 at, in Block b, Aiming aim, WeaponDef def, Vector3 from, ArmsHost arms)
    {
        float reach = def.Speed * def.Life;
        object was = g.Target;
        g.Target = null;
        int tries = 0;
        foreach (var (who, mark, _) in _hostile.Select(h => h with { Far = h.At.DistanceTo(from) }).Where(h => h.Far <= reach).OrderBy(h => h.Far))
        {
            if (tries++ >= Tries) break;
            if (!CanPoint(at, b, aim, mark - from) || !Clear(who, def, from, mark, arms)) continue;
            g.Target = who;
            if (who != was) (g.Moving, g.Round) = (false, false);
            return;
        }
    }

    /// <summary>Is a direction (world) in its range and clear of its own structure?</summary>
    bool CanPoint(Int3 at, in Block b, Aiming aim, Vector3 dir)
    {
        var (yaw, pitch) = Arcs.Angles(_v.Structure, b, aim, Local(dir));
        return pitch >= aim.Least && pitch <= aim.Most && Arcs.Clear(_v.Structure, at, yaw, pitch);
    }

    N.Vector3 Local(Vector3 dir) => GalHack.Physics.MathX.Unrotate(_v.Body.InParentRotation, dir.ToNumerics());

    /// <summary>Is it what a shot would meet first, and no sleeper nor the structure itself inside its burst?</summary>
    bool Clear(object who, WeaponDef def, Vector3 from, Vector3 mark, ArmsHost arms)
    {
        Vector3 dir = (mark - from).Normalized();
        if (!arms.Sweep(from.ToNumerics(), (mark + dir).ToNumerics(), _v, 0, 1f, out ShotHit hit) || hit.Thing != who && !(hit.Thing is Creature c && Hostile(c))) return false;
        if (def.Blast is not BlastPart blast) return true;
        if (from.DistanceTo(mark) <= blast.Radius + 2f) return false;
        foreach (Sleeper s in _v.Zone.Game.Sleepers)
            if (!s.Suit.Dead && s.Body.Zone == _v.Zone && s.Body.WorldFeet.DistanceTo(mark) <= blast.Radius + 1f) return false;
        return true;
    }

    // ---- Onto it -----------------------------------------------------------------------------------

    /// <summary>Turns a tick onto where its target will be when a shot gets there; true once on it.</summary>
    bool Follow(Gunner g, Int3 at, in Block b, Aiming aim, WeaponDef def, Vector3 from, ArmsHost arms, float dt)
    {
        if (!Stands(g.Target, arms, out Vector3 mark)) return false;
        Vector3 moves = g.Moving ? (mark - g.At) / dt : Vector3.Zero;
        g.Moves = g.Moving ? g.Moves.Lerp(moves, MathF.Min(1f, dt * 5f)) : Vector3.Zero;
        (g.At, g.Moving) = (mark, true);
        // Its shots carry the structure's own speed, and fall by their row's share of the gravity here.
        Vector3 by = g.Moves - _v.Body.InParentVelocity.ToGodot(), falls = arms.Gravity(from.ToNumerics()).ToGodot() * def.Gravity;
        Vector3 to = mark - from;
        for (int k = 0; k < 3; k++)
        {
            float t = to.Length() / def.Speed;
            to = mark - from + by * t - falls * (0.5f * t * t);
        }
        g.Onto = to;
        var (yaw, pitch) = Arcs.Angles(_v.Structure, b, aim, Local(to));
        if (pitch < aim.Least || pitch > aim.Most) return false;
        return Turn(g, at, aim, yaw, pitch, Mathf.DegToRad(def.Turn), dt);
    }

    /// <summary>
    /// A tick of its turn toward an aim, eased and never faster than its rate. Where its own structure stands in the way its barrels
    /// lift over it; if they can't, it goes round the other way.
    /// </summary>
    bool Turn(Gunner g, Int3 at, Aiming aim, float wantYaw, float wantPitch, float rate, float dt)
    {
        Structure s = _v.Structure;
        var (yaw, pitch) = s.AimOf(at) ?? (0f, 0f);
        float round = MathF.IEEERemainder(wantYaw - yaw, MathF.Tau), up = wantPitch - pitch;
        if (g.Round && MathF.Abs(round) > 0.05f) round -= MathF.CopySign(MathF.Tau, round);
        else g.Round = false;
        float Step(float left) => Math.Clamp(left * MathF.Min(1f, Ease * dt), -rate * dt, rate * dt);
        float nextYaw = yaw + Step(round), nextPitch = pitch + Step(up);
        if (!s.Aim(at, nextYaw, nextPitch))
        {
            float lift = MathF.Min(aim.Most, pitch + rate * dt);
            if (!s.Aim(at, nextYaw, lift) && !s.Aim(at, yaw, lift) || lift >= aim.Most - 1e-4f && s.AimOf(at)?.Yaw == yaw) g.Round = !g.Round;
            return false;
        }
        return MathF.Abs(round) <= OnMark && MathF.Abs(up) <= OnMark;
    }
}
