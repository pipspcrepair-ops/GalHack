using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Arms;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using BarKind = Slice.Game.SliceRules.BarKind;
using N = System.Numerics;

namespace Slice.Vessels;

/// <summary>What a slot's number does: switches it, picks it for the trigger, or runs it once.</summary>
public enum BarAct { Toggle, Select, Run }

/// <summary>A function on a structure's toolbar: its key (its kind's id, or "kind.block" for a slot per block type), its kind, and its block type for a slot per type.</summary>
public sealed record BarSlot(string Key, BarKind Kind, BlockType Type)
{
    public BarAct Act => StructureBar.ActOf(Kind);

    /// <summary>Its name on the slot: the kind's label, or its block's first word for a slot per type.</summary>
    public string Label => Kind.Label ?? Type?.Name.Split(' ')[0].ToUpperInvariant() ?? Kind.Id.ToUpperInvariant();
}

/// <summary>
/// A structure's toolbar in a command chair (design: Visor HUD layout; Empyrion's seated toolbar). Its slots fill from
/// the device catalogue (data/slice.json's structureBar): a kind shows once the structure has a block of one of its
/// functions, one slot for the kind or one per block type. What doesn't fit its nine slots goes on to more pages of nine
/// (<see cref="Pages"/>), turned with a key; the Core tab lists every function, to drag onto any slot. Equipment fills from the left end and core systems from the
/// right; the pilot's arrangement (<see cref="Structure.Bar"/>) wins and travels with the structure and its blueprint.
/// A toggle switches its blocks' lamps, the core's gravity or one of the structure's systems (<see cref="Vessel.SystemOn"/>);
/// a gun slot is picked for the trigger, and its guns fire along their blocks' facing with core storage's ammo; a working part's
/// slot (drills, mining lasers, harvesters) is picked the same, its key stepping through its modes, and the trigger held runs
/// every block of it (<see cref="StructureWork"/>), spinning it up, and let go spins it down.
/// </summary>
public sealed class StructureBar
{
    /// <summary>The slots of one page, one to a number key.</summary>
    public const int Slots = Slice.Items.PlayerInventory.ToolbarSlots;

    /// <summary>The bar's pages: as many as its functions fill, so none is ever left off; one for a craft of nine or fewer.</summary>
    public int Pages => Math.Max(1, (Functions.Count + Slots - 1) / Slots);

    int _page;
    /// <summary>The page the number keys work now, and the visor shows (the pilot's, not saved).</summary>
    public int Page => Math.Min(_page, Pages - 1);

    /// <summary>Turns to a page.</summary>
    public void Show(int page) => _page = Math.Clamp(page, 0, Pages - 1);

    /// <summary>Turns to the next page, and from the last back to the first.</summary>
    public void Turn() => _page = (Page + 1) % Pages;

    /// <summary>Whether anything on a page is picked for the trigger.</summary>
    public bool PickedOn(int page) => Arranged().Skip(page * Slots).Take(Slots).Any(f => f != null && Picked.Contains(f.Key));

    /// <summary>The systems the game itself reads by name: the core's gravity, life support, the fabricators and the shield.</summary>
    public const string Gravity = "gravity", LifeSupport = "life-support", Fabricators = "fabricators", Shields = "shields";

    readonly Vessel _v;
    List<BarSlot> _functions;
    /// <summary>Every block a picked slot would run: its guns and working parts.</summary>
    readonly List<(Int3 At, BarSlot Slot)> _picks = new();
    readonly List<(Int3 At, BlockType Type)> _running = new();
    StructureWork _work;
    readonly Dictionary<Int3, Gun> _loaded = new();
    /// <summary>Its guns as their shots know them (<see cref="Slice.Arms.Mount"/>), each made once: a gun fires many times a second.</summary>
    readonly Dictionary<Int3, Slice.Arms.Mount> _mounts = new();
    static readonly Int3 NoGun = new(int.MinValue, int.MinValue, int.MinValue);

    /// <summary>The gun block here as its shots know it; none given (a shot let go from no gun of its), every block of it stops the shot.</summary>
    public Slice.Arms.Mount MountOf(Int3? at) => _mounts.TryGetValue(at ?? NoGun, out var m) ? m : _mounts[at ?? NoGun] = new Slice.Arms.Mount(_v, at ?? NoGun);

    /// <summary>Each gun block's seconds of firing left (a cadence after each shot), its barrels spinning, or working part's (a pulse after the trigger), while it draws its power.</summary>
    readonly Dictionary<Int3, double> _firing = new();
    /// <summary>The switched kinds with any of their blocks on (a block switched changes the structure, so this follows).</summary>
    readonly HashSet<string> _lit = new(StringComparer.Ordinal);
    /// <summary>The slots with a block that works.</summary>
    readonly HashSet<string> _works = new(StringComparer.Ordinal);
    int _version = -1;

    /// <summary>Every block a slot runs is broken: it does nothing until one is repaired.</summary>
    public bool Broken(BarSlot f)
    {
        _ = Functions;
        return !_works.Contains(f.Key);
    }

    /// <summary>A turret's block function: its group on the bar is a slot per turret type, picked for the gunner's hand.</summary>
    public const string Turret = "turret";

    /// <summary>
    /// Is the turret group of this type picked (its slot on the bar): its turrets follow the gunner's aim and trigger, and their own AI
    /// stands down (DESIGN.md 12: gunnery by turret group). A group not picked is the AI's.
    /// </summary>
    public bool Holds(BlockType t) => t.Function == Turret && Functions.Any(f => f.Act == BarAct.Select && f.Type == t && Picked.Contains(f.Key));

    /// <summary>The gun slots picked for the trigger, by key (the pilot's, not saved).</summary>
    public readonly HashSet<string> Picked = new(StringComparer.Ordinal);

    public StructureBar(Vessel v) => _v = v;

    IReadOnlyList<BarKind> Kinds => _v.Zone.Data.Rules.StructureBar.Kinds;

    public static BarAct ActOf(BarKind k) => k.Act switch
    {
        "toggle" => BarAct.Toggle,
        "select" => BarAct.Select,
        "run" => BarAct.Run,
        _ => throw new InvalidDataException($"structureBar kind '{k.Id}': act '{k.Act}' is not toggle, select or run"),
    };

    static bool Right(BarKind k) => k.End switch
    {
        "left" => false,
        "right" => true,
        _ => throw new InvalidDataException($"structureBar kind '{k.Id}': end '{k.End}' is not left or right"),
    };

    static bool Brings(BarKind k, BlockType t) => k.Functions.Contains(t.Function);

    /// <summary>The functions its blocks bring, in data order (worked out again only when the structure has changed).</summary>
    public IReadOnlyList<BarSlot> Functions
    {
        get
        {
            Structure s = _v.Structure;
            if (_version == s.Version) return _functions;
            _version = s.Version;
            var types = new HashSet<BlockType>();
            foreach (var (_, b) in s.Devices()) types.Add(s.TypeOf(b));
            _functions = new List<BarSlot>();
            foreach (BarKind k in Kinds)
            {
                var brought = types.Where(t => Brings(k, t)).OrderBy(t => t.Index).ToList();
                if (brought.Count == 0) continue;
                if (k.PerType) _functions.AddRange(brought.Select(t => new BarSlot($"{k.Id}.{t.Id}", k, t)));
                else _functions.Add(new BarSlot(k.Id, k, null));
            }
            _picks.Clear();
            _lit.Clear();
            _works.Clear();
            foreach (var (at, b) in s.Devices())
            {
                BlockType t = s.TypeOf(b);
                foreach (BarSlot f in _functions)
                    if ((f.Type == t || f.Type == null && Brings(f.Kind, t)) && !b.Broken) _works.Add(f.Key);
                if (b.Broken) continue;
                if (_functions.FirstOrDefault(f => f.Act == BarAct.Select && (f.Type == t || f.Type == null && Brings(f.Kind, t))) is BarSlot pick) _picks.Add((at, pick));
                if (t.Switches && !b.Off)
                    foreach (BarKind k in Kinds)
                        if (Brings(k, t)) _lit.Add(k.Id);
            }
            foreach (Int3 gone in _loaded.Keys.Where(c => !(s.TryGet(c, out Block g) && _v.Zone.Data.Mounts.OfItem(s.TypeOf(g).Id) == _loaded[c].Def)).ToList()) _loaded.Remove(gone); // (a turret's too: it isn't on the trigger)
            Picked.RemoveWhere(k => _functions.All(f => f.Key != k));
            return _functions;
        }
    }

    /// <summary>The bar's slots, every page of nine after the last, left to right (null: empty): the pilot's arrangement first, then the rest from their ends.</summary>
    public BarSlot[] Arranged()
    {
        var slots = new BarSlot[Pages * Slots];
        IReadOnlyList<BarSlot> functions = Functions;
        var placed = new HashSet<string>(StringComparer.Ordinal);
        string[] saved = _v.Structure.Bar;
        for (int i = 0; saved != null && i < Math.Min(saved.Length, slots.Length); i++)
            if (saved[i] != null && functions.FirstOrDefault(f => f.Key == saved[i]) is BarSlot f && placed.Add(f.Key)) slots[i] = f;
        foreach (BarSlot f in functions.Where(f => !Right(f.Kind) && !placed.Contains(f.Key)))
            if (Array.IndexOf(slots, null) is int free and >= 0) slots[free] = f;
        foreach (BarSlot f in functions.Where(f => Right(f.Kind) && !placed.Contains(f.Key)).Reverse())
            if (Array.LastIndexOf(slots, null) is int free and >= 0) slots[free] = f;
        return slots;
    }

    /// <summary>The pilot moves a slot's function to another slot, on any page (the two swap), and the arrangement is kept with the structure.</summary>
    public void Move(int from, int to)
    {
        string[] keys = Arranged().Select(f => f?.Key).ToArray();
        if (from == to || from < 0 || to < 0 || from >= keys.Length || to >= keys.Length) return;
        (keys[from], keys[to]) = (keys[to], keys[from]);
        _v.Structure.Bar = keys;
    }

    /// <summary>Is a slot on: a toggle switched on, a gun picked for the trigger? A run slot is never on.</summary>
    public bool IsOn(BarSlot f)
    {
        _ = Functions; // the switched blocks' state follows the structure
        return f.Act switch
        {
            BarAct.Select => Picked.Contains(f.Key),
            BarAct.Run => false,
            _ when f.Kind.Id == Gravity => _v.Structure.GravityOn,
            _ when Switched(f.Kind) => _lit.Contains(f.Kind.Id),
            _ => _v.SystemOn(f.Kind.Id),
        };
    }

    /// <summary>A kind whose blocks have switches of their own (spotlights, turrets): its state is their Off flags.</summary>
    bool Switched(BarKind k) => _v.Structure.Catalogue.Types.Any(t => t != null && t.Switches && Brings(k, t));

    /// <summary>Does a turret of a slot's hold its fire for a block of ours (<see cref="Turrets.Holding"/>)?</summary>
    public bool Holding(BarSlot f) => _v.Turrets.AllHolding.Any(at => _v.Structure.TryGet(at, out Block b) && _v.Structure.TypeOf(b) is var t && (f.Type == t || f.Type == null && Brings(f.Kind, t)));

    /// <summary>A slot worked (counted over every page): a toggle switches, a gun is picked or let go, a working part steps through its modes and back to let go, a scanner scans.</summary>
    public void Press(Game.Game game, int slot)
    {
        if (Arranged().ElementAtOrDefault(slot) is not BarSlot f) return;
        switch (f.Act)
        {
            case BarAct.Select when f.Kind.Modes.Count > 1 && Picked.Contains(f.Key) && Mode(f) == f.Kind.Modes[0]:
                SetMode(f, true);
                return;
            case BarAct.Select:
                if (!Picked.Remove(f.Key)) Picked.Add(f.Key);
                if (f.Kind.Modes.Count > 1) SetMode(f, false);
                return;
            case BarAct.Run:
                if (Powered(f.Kind)) game.Scan(_v); // the structure's scanners' scan, at their range
                return;
        }
        bool on = !IsOn(f);
        if (f.Kind.Id == Gravity) _v.SetGravity(on);
        else if (Switched(f.Kind)) _v.SwitchBlocks(t => Brings(f.Kind, t), on);
        else _v.SetSystem(f.Kind.Id, on);
    }

    /// <summary>A slot's mode, as its blocks stand (their main mode or their other), or null for a slot of one.</summary>
    public string Mode(BarSlot f)
    {
        if (f.Kind.Modes.Count == 0) return null;
        _ = Functions;
        bool alt = _picks.Any(p => p.Slot == f && _v.Structure.TryGet(p.At, out Block b) && b.Alt);
        return f.Kind.Modes[alt && f.Kind.Modes.Count > 1 ? 1 : 0];
    }

    /// <summary>Puts every block of a slot in its other mode, or back in its main one: only their looks change (their mode lights).</summary>
    void SetMode(BarSlot f, bool alt) => _v.FlagBlocks(t => Brings(f.Kind, t) && (f.Type == null || f.Type == t), BlockFlags.Alt, alt, t => t.Collide != Collide.Parts);

    /// <summary>Is it a gun slot (its value is its rounds)?</summary>
    public bool Armed(BarSlot f) => f.Type != null && _v.Zone.Data.Mounts.OfItem(f.Type.Id) is WeaponDef;

    /// <summary>The vessel's working parts at work, and what they have done.</summary>
    public StructureWork Work => _work ??= new StructureWork(_v);

    /// <summary>Whether a kind of the bar's devices may work now: the structure has power to give (each draws its share of it as it works).</summary>
    public bool Powered(BarKind kind) => _v.Powered;

    /// <summary>Is the gun or working part at this cell at work (a gun a cadence after its last shot): a part draws its power while it is, a gun pays by the shot.</summary>
    public bool Firing(Int3 at) => _firing.TryGetValue(at, out double left) && left > 0;

    /// <summary>
    /// The guns' firing runs down with time (the power tick calls this), and so does the wait of every gun nobody has worked since the last:
    /// its cadence, its reload, a shot already building leaves (T7.55). One that was worked had its tick then (<see cref="Shoot"/>), so none has two.
    /// </summary>
    public void Cool(double dt)
    {
        foreach (Int3 at in _loaded.Keys)
            if (!_worked.Contains(at)) Run(at, null, _v.Zone.Arms, (float)dt, false, false, null);
        _worked.Clear();
        if (_firing.Count == 0) return;
        foreach (Int3 at in _firing.Keys.ToList())
            if ((_firing[at] -= dt) <= 0)
            {
                _firing.Remove(at);
                _v.Structure.SpinInput(at, false); // a working part let go spins down
            }
    }

    // ---- Guns -----------------------------------------------------------------------------------

    /// <summary>The guns whose trigger was worked since the last power tick.</summary>
    readonly HashSet<Int3> _worked = new();

    /// <summary>
    /// A gun block's magazine and cadence (shared/Arms' Gun), its ammo taken from core storage (a gun with none, an energy weapon,
    /// fires on its power alone); each shot's energy is paid at once off the structure's bank, and a shot it can't pay isn't fired.
    /// </summary>
    Gun GunAt(Int3 at, WeaponDef def)
    {
        if (_loaded.TryGetValue(at, out Gun gun)) return gun;
        var items = _v.Zone.Data.Items;
        gun = new Gun(def)
        {
            Pay = () => _v.Power.Pay(def.Energy),
            Take = (id, n) => id == "" ? n : _v.Storage.Remove(id, n),
            Available = id => id == "" ? 1 : _v.Storage.Count(id),
            RoundsOf = id => items.TryGet(id, out var it) && it.Rounds > 0 ? it.Rounds : 1,
        };
        _loaded[at] = gun;
        return gun;
    }

    /// <summary>Rounds a gun slot has to fire: in its guns' magazines and in core storage.</summary>
    public int Rounds(BarSlot f)
    {
        if (f.Act != BarAct.Select || f.Type == null || _v.Zone.Data.Mounts.OfItem(f.Type.Id) is not WeaponDef def) return 0;
        int loaded = _picks.Where(g => g.Slot == f && _loaded.ContainsKey(g.At)).Sum(g => _loaded[g.At].Loaded);
        if (def.Ammo == "") return loaded + _picks.Count(g => g.Slot == f) * def.Magazine; // its power: a magazine each to come
        var items = _v.Zone.Data.Items;
        return loaded + _v.Storage.Count(def.Ammo) * (items.TryGet(def.Ammo, out var ammo) && ammo.Rounds > 0 ? ammo.Rounds : 1);
    }

    /// <summary>
    /// One tick of the pilot's trigger: every gun of a picked slot fires (<see cref="Shoot"/>); the others only finish their
    /// reloads. Held, every working part of a picked slot runs (its spin input held, its draw on, a pulse past the trigger).
    /// </summary>
    public void Fire(Slice.Player.Sleeper pilot, Slice.Arms.ArmsHost arms, float dt, bool held, bool pressed)
    {
        _ = Functions;
        if (_picks.Count == 0) return;
        Structure s = _v.Structure;
        _running.Clear();
        foreach (var (at, f) in _picks)
        {
            if (!s.TryGet(at, out Block b)) continue;
            BlockType t = s.TypeOf(b);
            bool on = Picked.Contains(f.Key) && Powered(f.Kind);
            if (t.Function == Turret) continue; // (a turret group picked is the gunner's: Turrets aims and fires it)
            if (_v.Zone.Data.Mounts.OfItem(t.Id) is WeaponDef)
            {
                Shoot(at, pilot, arms, dt, on && held, on && pressed);
                continue;
            }
            if (!on || !held || !_v.Zone.Data.Rules.Working.ContainsKey(t.Id)) continue;
            _firing[at] = _v.Zone.Data.Rules.Tool.DigInterval;
            s.SpinInput(at, true);
            _running.Add((at, t));
        }
        if (_running.Count > 0 || _work != null) Work.Tick(pilot, arms, dt, _running);
    }

    /// <summary>
    /// The one shot path of every weapon block on the structure, a fixed gun on the pilot's trigger or a turret on its own fire input
    /// (its gunner or its aim, F58 slice 3): one tick of its trigger, held or just pressed. While powered and switched on it fires along
    /// its barrels from its muzzle (a turret's as aimed), carried at the structure's own velocity, through shared/Arms' shots (whoever
    /// is <paramref name="by"/>'s; no one's for a turret firing by itself), with core storage's ammo; its recoil and shake go with each shot (<see cref="Slice.Arms.ArmsHost.FireMounted"/>).
    /// Its barrels spin up while held, down once let go (<see cref="Cool"/>). Aimed <paramref name="onto"/> a point, its bores meet there,
    /// each off to a side of the line it turns on as it is: along that line they would all pass beside what is smaller than the gun.
    /// </summary>
    public void Shoot(Int3 at, Slice.Player.Sleeper by, Slice.Arms.ArmsHost arms, float dt, bool held, bool pressed, Vector3? onto = null)
    {
        _worked.Add(at);
        Run(at, by, arms, dt, held, pressed, onto);
    }

    void Run(Int3 at, Slice.Player.Sleeper by, Slice.Arms.ArmsHost arms, float dt, bool held, bool pressed, Vector3? onto)
    {
        Structure s = _v.Structure;
        if (!s.TryGet(at, out Block b) || _v.Zone.Data.Mounts.OfItem(s.TypeOf(b).Id) is not WeaponDef def) return;
        bool on = _v.Powered && !b.Off && !b.Broken;
        held &= on;
        pressed &= on;
        Gun gun = GunAt(at, def);
        if (pressed && gun.Loaded == 0 && !gun.Reloading) gun.LoadNow(); // a gun aboard is kept loaded: it fires at once
        if (held)
        {
            s.SpinInput(at, true);
            _firing[at] = Math.Max(_firing.GetValueOrDefault(at), 0.1);
        }
        if (!on) gun.Lose();
        bool building = gun.BuildLeft > 0f;
        int shots = gun.Tick(dt, held, pressed, out _);
        if (gun.BuildLeft > 0f)
        {
            // Its shot building at the muzzle it will leave from (the plasma's glow and hum).
            var (mouth, _) = MuzzleOf(at, b, _volley.GetValueOrDefault(at) + 1);
            arms.Building(def, mouth, 1f - gun.BuildLeft / def.Lead, gun, !building);
        }
        if (shots <= 0) return;
        _firing[at] = def.SecondsPerShot;
        for (int k = 0; k < shots; k++)
        {
            var (from, behind) = MuzzleOf(at, b, _volley[at] = _volley.GetValueOrDefault(at) + 1);
            arms.FireMounted(def, from, ((onto ?? from + from - behind) - from).Normalized(), _v.Body.InParentVelocity.ToGodot(), _v, by, at);
        }
    }

    /// <summary>
    /// Where the picked fixed guns' shots land (the visor's aim cursor): each gun's own line from its muzzle along its barrel, to the
    /// first thing its shot would meet within its reach, a block of its own structure's too, or its reach; the cursor the middle of those points (one line from between
    /// the guns met a plant standing between them, which their shots passed either side of). A gun stopped short is left out of the middle, which would hang in the air
    /// between what stops it and where the rest land: one whose shot ends nearer than its ship is long (<see cref="ShortAtMost"/> at most, or a long ship would leave
    /// out the gun that hits when another misses), and not half as far off as the farthest one's. Null when none is picked.
    /// </summary>
    public Vector3? AimPoint(Slice.Arms.ArmsHost arms)
    {
        _ = Functions;
        Structure s = _v.Structure;
        _landing.Clear();
        float farthest = 0f;
        foreach (var (at, f) in _picks)
        {
            if (!Picked.Contains(f.Key) || !s.TryGet(at, out Block b) || s.TypeOf(b).Function == Turret || _v.Zone.Data.Mounts.OfItem(s.TypeOf(b).Id) is not WeaponDef def) continue;
            var (mouth, behind) = MuzzleOf(at, b, _volley.GetValueOrDefault(at) + 1);
            Vector3 end = mouth + (mouth - behind).Normalized() * (def.Speed * def.Life);
            if (arms.Sweep(mouth.ToNumerics(), end.ToNumerics(), MountOf(at), 0, 0f, out var hit)) end = hit.Point.ToGodot();
            float off = mouth.DistanceTo(end);
            _landing.Add((at, end, off));
            farthest = MathF.Max(farthest, off);
        }
        if (_landing.Count == 0) return null;
        var (low, high) = s.Bounds();
        Int3 size = high - low + new Int3(1, 1, 1);
        float near = MathF.Min(MathF.Min(Math.Max(size.X, Math.Max(size.Y, size.Z)) * s.Grid.CellSize, ShortAtMost), farthest * 0.5f);
        Vector3 sum = Vector3.Zero;
        int n = 0;
        foreach (var (at, end, off) in _landing)
        {
            if (off < near * (_short.Contains(at) ? BackIn : 1f)) _short.Add(at);
            else
            {
                _short.Remove(at);
                (sum, n) = (sum + end, n + 1);
            }
        }
        return sum / n; // (the farthest is never left out)
    }

    /// <summary>The farthest off a gun can be stopped and count as stopped short, m; and how much farther than the limit its shot must reach to count again, so that a ship drifting on the limit doesn't shake the cursor.</summary>
    const float ShortAtMost = 20f, BackIn = 1.15f;

    /// <summary>Where each picked gun's shot lands as the cursor was last asked for, and how far off its muzzle; and the guns stopped short then.</summary>
    readonly List<(Int3 Gun, Vector3 At, float Off)> _landing = new();
    readonly HashSet<Int3> _short = new();

    /// <summary>The muzzle of every gun on it, world (tests: where its next shots leave from).</summary>
    public IEnumerable<Vector3> Muzzles()
    {
        _ = Functions;
        Structure s = _v.Structure;
        foreach (var (at, f) in _picks)
            if (Armed(f) && s.TryGet(at, out Block b)) yield return MuzzleOf(at, b, _volley.GetValueOrDefault(at) + 1).From;
    }

    /// <summary>Shots fired by each gun, so its bores fire in turn.</summary>
    readonly Dictionary<Int3, int> _volley = new();

    /// <summary>Where a gun's kth shot leaves (the mouth of its bores in turn, as its aim has it), world, and a point behind it on its line.</summary>
    public (Vector3 From, Vector3 Behind) MuzzleOf(Int3 at, Block b, int k)
    {
        Structure s = _v.Structure;
        var (yaw, pitch) = s.AimOf(at) ?? (0f, 0f);
        var (mouth, behind) = Bores.Muzzle(s.LookOf(b), k, yaw, pitch);
        float cell = s.Grid.CellSize;
        return (_v.ToWorld(s.PointOf(at, b, mouth) * cell), _v.ToWorld(s.PointOf(at, b, behind) * cell));
    }
}
