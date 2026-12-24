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
/// or the structure itself is inside the burst; its gunner's trigger too, while a shot straying as far as its gun's do could meet its own
/// structure or pass close by another of its guns (<see cref="Strays"/>). One killed or gone, it looks for the next at once.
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
    /// <summary>How many lines all its turrets together look along for their own hull in a tick; what is left over waits for the next, its fire held.</summary>
    public int Lines { get; set; } = 5;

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
        /// <summary>How long it still shows that it holds its fire for a block of ours, s.</summary>
        public float Holds;
    }

    /// <summary>How long the sign that a turret holds its fire stays after it last did, s: a mark that moves shuts and clears its line many times a second.</summary>
    const float HoldShown = 0.5f;

    readonly Vessel _v;
    readonly Dictionary<Int3, Gunner> _gunners = new();
    /// <summary>Its turrets and their rows, read again when the build changes.</summary>
    readonly List<(Int3 At, WeaponDef Row)> _turrets = new();
    int _version = -1;
    readonly List<(object Who, Vector3 At, float Far)> _hostile = new();

    /// <summary>Its turrets' spread, a stream of their own.</summary>
    public Rng Spread { get; } = Rng.For(0, "turrets");

    /// <summary>What of ours stands in its turrets' cones of fire.</summary>
    public FireCone Cone { get; }
    /// <summary>Ticks a turret with a target, on it and its line clear, held its fire for a block of ours: nearer than its target or beside it, or behind it (tests).</summary>
    public int HeldBefore { get; private set; }
    public int HeldBehind { get; private set; }
    /// <summary>And ticks it held because that wasn't worked out yet (tests).</summary>
    public int HeldUnknown { get; private set; }
    /// <summary>Ticks a turret held or fired with a target it was on, its line clear (tests: what the two above are a share of).</summary>
    public int Ready { get; private set; }

    public Turrets(Vessel v) => (_v, Cone) = (v, new FireCone(v));

    /// <summary>
    /// Each kind of turret made and looked along once on a hull no one sees, while the game is still loading: the first look of all costs
    /// ten times any other (the runtime compiles its code then, and reads each turret's shape), so it is paid here and never in a fight.
    /// </summary>
    public static void WarmUp(Game.GameData data)
    {
        var s = new Structure(data.Catalogue);
        var guns = new List<Int3>();
        foreach (WeaponDef row in data.Mounts.All)
            if (data.Catalogue.TryGetType(row.Item, out BlockType type) && type.Function == "turret")
            {
                Int3 at = new(guns.Count * 6, 0, 0), wall = new(guns.Count * 6, 0, 5);
                s.Set(at, Building.Make(s, type));
                s.Set(wall, Building.Make(s, data.Catalogue.Types.First(t => t is { IsArmor: true })));
                guns.Add(at);
            }
        var looks = new Straying(s, guns, 1f / s.Grid.CellSize);
        foreach (bool cut in new[] { false, true })
        {
            if (cut && guns.Count > 0) s.Clear(new Int3(0, 0, 5));
            foreach (Int3 at in guns)
                for (int k = 0; k < 6; k++)
                {
                    looks.Mouth(at, k, 0.2f);
                    looks.Strays(at, k, 0.2f, 0.05f);
                }
        }
    }

    /// <summary>The gunner's hand for the next tick: who, the point they aim at (world), and their trigger.</summary>
    (Slice.Player.Sleeper By, Vector3 Mark, bool Held, bool Pressed)? _hand;

    /// <summary>
    /// A seated gunner's hand this tick (<see cref="Slice.Game.Game"/>, after the physics): what the next tick turns their groups onto
    /// and fires. Given each tick they hold the role; once it isn't, their groups are the AI's again.
    /// </summary>
    public void Man(Slice.Player.Sleeper by, Vector3 mark, bool held, bool pressed) => _hand = (by, mark, held, pressed);

    /// <summary>What the turret anchored here is after, or null.</summary>
    public object TargetOf(Int3 at) => _gunners.GetValueOrDefault(at)?.Target;

    /// <summary>
    /// Is the turret anchored here on its target, its line to it clear, and holding its fire because a shot might hit a block of ours (or its
    /// gunner's trigger held for nothing because of one)? It shows on its head and in the bar (owner, 24 Dec: a turret holding fire shows it).
    /// </summary>
    public bool Holding(Int3 at) => _gunners.TryGetValue(at, out Gunner g) && g.Holds > 0f;

    /// <summary>Those that are.</summary>
    public IEnumerable<Int3> AllHolding => _gunners.Where(g => g.Value.Holds > 0f).Select(g => g.Key);

    /// <summary>Its guns and turrets as its build stands, listed again when that changes.</summary>
    void List()
    {
        Structure s = _v.Structure;
        if (_version == s.Version) return;
        _version = s.Version;
        _turrets.Clear();
        var were = _guns.ToList();
        _guns.Clear();
        foreach (var (at, b) in s.Devices())
            if (_v.Zone.Data.Mounts.OfItem(s.TypeOf(b).Id) is WeaponDef row)
            {
                _guns.Add((at, b.Type, b.Rot));
                if (s.TypeOf(b).Function == "turret") _turrets.Add((at, row));
            }
        // (Kept from build to build while its guns are the same: it follows the edits itself.)
        if (_straying == null || !were.SequenceEqual(_guns)) _straying = new Straying(s, _guns.Select(g => g.At).ToList(), 1f / s.Grid.CellSize);
        foreach (Int3 gone in _gunners.Keys.Where(k => !_turrets.Any(t => t.At == k)).ToList()) _gunners.Remove(gone);
    }

    public void Tick(float dt, ArmsHost arms)
    {
        var hand = _hand;
        _hand = null;
        if (dt <= 0f || arms == null || !_v.IsPlayers || !_v.Powered) { _gunners.Clear(); return; }
        Structure s = _v.Structure;
        List();
        _straying.Left = Lines;
        Cone.Begin(dt);
        bool listed = false;
        _first = _turrets.Count > 0 ? (_first + 1) % _turrets.Count : 0; // (each first in its turn, so none waits on the others for its looks)
        for (int k = 0; k < _turrets.Count; k++)
        {
            var (at, def) = _turrets[(_first + k) % _turrets.Count];
            if (!s.TryGet(at, out Block b) || b.Off || b.Broken || Aiming.Of(s.LookOf(b)) is not Aiming aim) { _gunners.Remove(at); continue; }
            if (!_gunners.TryGetValue(at, out Gunner g)) _gunners[at] = g = new Gunner { LookIn = LookEvery * (_gunners.Count % 4) / 4f };
            g.Holds = Math.Max(0f, g.Holds - dt);
            Vector3 from = _v.ToWorld(s.PointOf(at, b, aim.Pitch.Pivot) * s.Grid.CellSize);
            if (hand is { } h && _v.Bar.Holds(s.TypeOf(b)))
            {
                // The gunner's: onto their mark at its own rate, as far as it can point, and their trigger; its shots theirs. Along its
                // barrels till it is on the mark (a shot goes where the gun points, not where it is wanted).
                (g.Target, g.Moving, g.Rest) = (null, false, 0f);
                var (wantYaw, wantPitch) = Arcs.Angles(s, b, aim, Local(h.Mark - from));
                // A mark its own structure hides from it: it holds where it is, and its fire (its barrels can't point there, and going round won't help).
                float upTo = Math.Clamp(wantPitch, aim.Least, aim.Most);
                bool clear = Arcs.Clear(s, at, wantYaw, upTo), on = clear && Turn(g, at, aim, wantYaw, upTo, Mathf.DegToRad(def.Turn), dt) && upTo == wantPitch;
                bool? stray = clear ? Strays(at, b, def) : null;
                bool may = stray == false;
                if (stray == true && h.Held) g.Holds = HoldShown;
                _v.Bar.Shoot(at, h.By, arms, dt, h.Held && may, h.Pressed && may, on ? h.Mark : null);
                continue;
            }
            bool there = g.Target != null && Stands(g.Target, arms, out _);
            if ((g.LookIn -= dt) <= 0f || g.Target != null && !there)
            {
                if (!listed) { List(arms); listed = true; }
                g.LookIn = Look(g, at, b, aim, def, from, arms) ? LookEvery : 0f;
            }
            bool held = g.Target != null && Follow(g, at, b, aim, def, from, arms, dt) && Clear(g.Target, at, def, from, g.At, arms) == true && !Strays(g, at, b, def) && !Ours(g, at, def, from, arms);
            // Its trigger is its own only while it has something to shoot at, and till its magazine is full again after.
            if (held) g.Rest = def.Reload + 1f;
            else if (g.Target == null && (g.Rest -= dt) <= 0f) continue;
            _v.Bar.Shoot(at, null, arms, dt, held, held, from + g.Onto); // (pressed too: an empty gun loads on a pull)
        }
    }

    /// <summary>May one of its shots, its spread counted, hit its own structure (or that isn't worked out yet)?</summary>
    bool Strays(Gunner g, Int3 at, in Block b, WeaponDef def)
    {
        bool? stray = Strays(at, b, def);
        if (stray == true) g.Holds = HoldShown;
        return stray != false;
    }

    /// <summary>Is a block of ours in its cone of fire (or may be, not yet worked out)? Counted, for what it costs a fight.</summary>
    bool Ours(Gunner g, Int3 at, WeaponDef def, Vector3 from, ArmsHost arms)
    {
        Ready++;
        bool? shut = Cone.Shut(at, def, from, g.Onto, arms, out float far);
        if (shut == true && far > from.DistanceTo(g.At)) HeldBehind++;
        else if (shut == true) HeldBefore++;
        else if (shut == null) HeldUnknown++;
        if (shut == true || shut == null && g.Holds > 0f) g.Holds = HoldShown;
        return shut != false;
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

    /// <summary>Takes the closest hostile in reach that it can point at and see, or none. False: it may look no more this tick, and keeps the one it has till it has looked on.</summary>
    bool Look(Gunner g, Int3 at, in Block b, Aiming aim, WeaponDef def, Vector3 from, ArmsHost arms)
    {
        float reach = def.Speed * def.Life;
        object was = g.Target;
        g.Target = null;
        int tries = 0;
        bool barred = false;
        foreach (var (who, mark, _) in _hostile.Select(h => h with { Far = h.At.DistanceTo(from) }).Where(h => h.Far <= reach).OrderBy(h => h.Far))
        {
            if (tries++ >= Tries) break;
            bool? points = CanPoint(at, b, aim, def, mark - from);
            if (points == null)
            {
                g.Target = was != null && Stands(was, arms, out _) ? was : null;
                return false;
            }
            if (points == false) continue;
            bool? clear = Clear(who, at, def, from, mark, arms), ours = clear == false ? OnlyOurs(who, at, from, mark, arms) : false;
            if (clear == false && ours != null) { barred |= ours == true; continue; }
            bool? shut = clear == null || ours == null ? null : Cone.Shut(at, def, from, mark - from, arms, out _);
            if (shut == true) { barred = true; continue; }
            if (shut == null)
            {
                // Not known yet: it keeps to the one it has, and to its sign, till it is.
                if (g.Holds > 0f) g.Holds = HoldShown;
                g.Target = was != null && Stands(was, arms, out _) ? was : null;
                return false;
            }
            g.Target = who;
            if (who != was) (g.Moving, g.Round) = (false, false);
            return true;
        }
        if (barred) g.Holds = HoldShown; // (it has someone to shoot at, and only a block of ours stops it)
        return true;
    }

    /// <summary>
    /// Would a shot let go as it is aimed, straying as far as its gun's do, meet its own structure, or pass within a metre of another of
    /// its guns (owner, 22 Dec: "make sure turrets and guns are not in each other's line of fire from any angle")? A craft rolling or
    /// turning turns its own hull into a shot on its way past it, as the shot's own kick does to a light one, so the faster it turns the more
    /// is allowed for, a degree
    /// at a time; its aim is taken to the half degree. <see cref="Straying"/> answers, looking again only where it must: a turret on a moving mark asks every tick.
    /// </summary>
    public bool Strays(Int3 at)
    {
        if (!_v.Structure.TryGet(at, out Block b) || _v.Zone.Data.Mounts.OfItem(_v.Structure.TypeOf(b).Id) is not WeaponDef def) return false;
        List();
        int left = _straying.Left;
        _straying.Left = int.MaxValue; // (asked from outside its tick: answered whatever it costs)
        bool strays = Strays(at, b, def) == true;
        _straying.Left = left;
        return strays;
    }

    bool? Strays(Int3 at, in Block b, WeaponDef def) => _v.Structure.AimOf(at) is var (yaw, pitch) ? Strays(at, b, def, yaw, pitch) : false;

    bool? Strays(Int3 at, in Block b, WeaponDef def, float yaw, float pitch)
    {
        List();
        const float grain = MathF.PI / 360f;
        // How far its hull turns, about its middle, while a shot goes its whole length: at most this much of the shot's line, wherever the gun stands.
        var (low, high) = _v.Structure.Bounds();
        float length = (high.ToVector3() - low.ToVector3() + N.Vector3.One).Length() * _v.Structure.Grid.CellSize;
        int turned = def.Speed > 0f ? (int)MathF.Ceiling((_v.Body.AngularVelocity.Length() + Kick(at, b, def, yaw, pitch)) * 1.5f * length / def.Speed / (2f * grain) - 0.01f) : 0;
        float most = Mathf.DegToRad(def.Spread + (def.Pellets is { Count: > 1 } p ? p.Spread : 0f)) + grain + turned * 2f * grain; // (and as far off as the grain is wide)
        return _straying.Strays(at, MathF.Round(yaw / grain) * grain, MathF.Round(pitch / grain) * grain, most);
    }

    /// <summary>How fast a gun's own shot sets its craft turning, radians a second: its recoil at the muzzle, off the craft's middle.</summary>
    float Kick(Int3 at, in Block b, WeaponDef def, float yaw, float pitch)
    {
        if (def.Recoil <= 0f || _v.Structure.Mode != GalHack.Structures.CoreMode.Flight) return 0f; // (a base stands fast, and a hover craft's plates hold it level)
        Structure s = _v.Structure;
        var (from, dir) = _straying.Mouth(at, yaw, pitch);
        N.Vector3 turn = N.Vector3.Cross(from * s.Grid.CellSize - _v.Body.CenterOfMass, dir * def.Recoil), hold = N.Vector3.Max(_v.Body.Inertia, N.Vector3.One);
        return (turn / hold).Length();
    }

    /// <summary>Every gun block of it, fixed and turret, and how far off each turret's aims its shots may stray (<see cref="Strays"/>).</summary>
    readonly List<(Int3 At, ushort Type, byte Rot)> _guns = new();
    Straying _straying;

    /// <summary>The turret that goes first this tick.</summary>
    int _first;

    /// <summary>Is a direction (world) in its range, clear of its own structure, and clear for what strays? Null: not known till it may look again.</summary>
    bool? CanPoint(Int3 at, in Block b, Aiming aim, WeaponDef def, Vector3 dir)
    {
        var (yaw, pitch) = Arcs.Angles(_v.Structure, b, aim, Local(dir));
        return pitch >= aim.Least && pitch <= aim.Most && Arcs.Clear(_v.Structure, at, yaw, pitch) ? !Strays(at, b, def, yaw, pitch) : false;
    }

    /// <summary>What keeps the turret anchored here off someone, one thing after another as <see cref="Look"/> asks, each worked out whatever it costs (tests).</summary>
    internal string Stops(Int3 at, object who, ArmsHost arms)
    {
        if (!_v.Structure.TryGet(at, out Block b) || _v.Zone.Data.Mounts.OfItem(_v.Structure.TypeOf(b).Id) is not WeaponDef def || Aiming.Of(_v.Structure.LookOf(b)) is not Aiming aim) return "no turret";
        List();
        if (!Stands(who, arms, out Vector3 mark)) return "not one it shoots at";
        Vector3 from = _v.ToWorld(_v.Structure.PointOf(at, b, aim.Pitch.Pivot) * _v.Structure.Grid.CellSize);
        var (yaw, pitch) = Arcs.Angles(_v.Structure, b, aim, Local(mark - from));
        string to = $"{from.DistanceTo(mark):F1} m off, {Mathf.RadToDeg(pitch):F1} degrees up";
        if (mark.DistanceTo(from) > def.Speed * def.Life) return $"{to}: out of its reach";
        if (pitch < aim.Least || pitch > aim.Most) return $"{to}: it points no lower than {Mathf.RadToDeg(aim.Least):F0}";
        if (!Arcs.Clear(_v.Structure, at, yaw, pitch)) return $"{to}: its own structure stands in its barrels' line";
        int left = _straying.Left, lines = Cone.Lines;
        _straying.Left = int.MaxValue;
        bool? strays = Strays(at, b, def, yaw, pitch);
        _straying.Left = left;
        if (strays == true) return $"{to}: what strays would meet its own structure";
        bool? line = Clear(who, at, def, from, mark, arms);
        if (line != true) return $"{to}: {(line == null ? "its line not worked out" : "no clear line")}";
        bool? shut = Cone.Shut(at, def, from, mark - from, arms, out float far);
        return $"{to}: {(shut == null ? "its cone not worked out" : shut == true ? $"a block of ours in its cone {far:F1} m off" : "nothing")}";
    }

    N.Vector3 Local(Vector3 dir) => GalHack.Physics.MathX.Unrotate(_v.Body.Rotation, dir.ToNumerics());

    /// <summary>Is it what a shot would meet first, and no sleeper nor the structure itself inside its burst? Null: the land on its line isn't known yet.</summary>
    bool? Clear(object who, Int3 at, WeaponDef def, Vector3 from, Vector3 mark, ArmsHost arms)
    {
        Vector3 dir = (mark - from).Normalized();
        bool? met = arms.Look(from.ToNumerics(), (mark + dir).ToNumerics(), _v.Bar.MountOf(at), out ShotHit hit);
        if (met == null) return null;
        if (met == false || hit.Thing != who && !(hit.Thing is Creature c && Hostile(c))) return false;
        if (def.Blast is not BlastPart blast) return true;
        if (from.DistanceTo(mark) <= blast.Radius + 2f) return false;
        foreach (Sleeper s in _v.Zone.Game.Sleepers)
            if (!s.Suit.Dead && s.Body.Zone == _v.Zone && s.Body.WorldFeet.DistanceTo(mark) <= blast.Radius + 1f) return false;
        return true;
    }

    /// <summary>Does nothing but blocks of ours stand between it and this one: would it have a clear line with them gone? Null: not known yet.</summary>
    bool? OnlyOurs(object who, Int3 at, Vector3 from, Vector3 mark, ArmsHost arms)
    {
        Vector3 on = (mark - from).Normalized();
        object past = _v.Bar.MountOf(at);
        for (int i = 0; i < 4; i++)
        {
            bool? met = arms.Look(from.ToNumerics(), (mark + on).ToNumerics(), past, out ShotHit hit);
            if (met != true) return met;
            if (hit.Thing == who) return i > 0;
            if (hit.Kind != HitKind.Block || hit.Thing is not Vessel { Structure.Claim.Ours: true } ours || ours == _v) return false;
            (from, past) = (hit.Point.ToGodot(), ours);
        }
        return false;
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
        Vector3 by = g.Moves - _v.Body.Velocity.ToGodot(), falls = arms.Gravity(from.ToNumerics()).ToGodot() * def.Gravity;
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
