using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using GalHack.Structures;

namespace GalHack.Items.Bridge;

/// <summary>What a device is doing: the measures its draw follows (power.json "draw"). Each reads 0 to 1.</summary>
public enum PowerState { Lifting, Throttle, Turning, Hovering, Lit, Airing, Working, Seated, On, Firing, Up, Recharging, Engaged, Gravity, Healing }

/// <summary>
/// A drive's jump fuel: the item it burns from core storage, how many per <see cref="Unit"/> (AU or LY), the seconds it
/// spools before it jumps, by block id the farthest one jump of it goes (none: as far as its fuel takes it), and by block id
/// a spool of its own (none: <see cref="Spool"/>).
/// </summary>
public sealed record DriveFuel(string Item, double Per, string Unit, double Spool, IReadOnlyDictionary<string, double> Reach, IReadOnlyDictionary<string, double> Spools)
{
    /// <summary>The fuel items a jump of so far (AU or LY) burns: whole items, rounded up.</summary>
    public int Burn(double distance) => (int)Math.Ceiling(distance * Per - 1e-9);
}

/// <summary>A shield generator's figures: the hit points it holds and how many it recharges a second at full power.</summary>
/// <param name="Reach">The bubble's long semi-axis R in metres, along the craft's fore-aft axis (<see cref="ShieldBubble"/>).</param>
public readonly record struct ShieldBlock(double Hp, double Recharge, double Reach);

/// <summary>
/// shared/Items/data/power.json: the energy in a unit of fuel, the capacitor bank's leak, what makes each
/// function draw, the drives' jump fuels, the shields and the solar panels. Generator fuel is every item with fuel units,
/// burnt in <see cref="Fuels"/> order.
/// </summary>
public sealed class PowerRules
{
    public const string FileName = "power.json";

    public double FuelUnitMJ { get; private init; }

    /// <summary>The share of a capacitor bank's full charge it loses an hour, whatever it is doing.</summary>
    public double LeakPerHour { get; private init; }

    /// <summary>The share of its full charge a bank that ran to nothing holds again before it gives power (<see cref="StructurePower.Brownout"/>).</summary>
    public double BrownoutEnds { get; private init; }

    /// <summary>By block function: each state it draws in, and the share of the block's power it draws there.</summary>
    public IReadOnlyDictionary<string, (PowerState State, double Share)[]> Draw { get; private init; }

    /// <summary>The states paid first (power.json "first"): what holds a structure up, its core's gravity, its Life Support and its lights.</summary>
    public IReadOnlySet<PowerState> First { get; private init; }

    /// <summary>By block function: the drive's jump fuel.</summary>
    public IReadOnlyDictionary<string, DriveFuel> Drives { get; private init; }

    /// <summary>Fold crystal a shield burns per hit point it recharges, and each shield block's figures by id.</summary>
    public double ShieldFoldPerHp { get; private init; }

    /// <summary>A bubble's half width and half height over its reach, and the seconds it takes to grow out from its generator to its full size.</summary>
    public double ShieldAcross { get; private init; }
    public double ShieldGrowSeconds { get; private init; }

    /// <summary>The item a shield burns while it recharges (fold crystal).</summary>
    public string ShieldFuel { get; private init; }
    public IReadOnlyDictionary<string, ShieldBlock> Shields { get; private init; }

    /// <summary>The share of the sun a full cloud cover takes from the solar panels.</summary>
    public double SolarCloudCut { get; private init; }

    /// <summary>A teleporter's send: seconds of its block's power, paid at once off the sending structure's bank.</summary>
    public double SendSeconds { get; private init; }

    /// <summary>
    /// Generator fuels in the order a generator takes them from core storage: the least efficient first (fewest
    /// units per storage unit, then per item). The bulkiest fuel goes first, which frees the most room in the hold
    /// for each unit burnt, and the dense fuel is kept for when it counts.
    /// </summary>
    public IReadOnlyList<ItemDef> Fuels { get; private init; }

    public static PowerRules LoadDirectory(string dir, ItemCatalogue items) => Parse(File.ReadAllText(Path.Combine(dir, FileName)), items);

    public static PowerRules Parse(string json, ItemCatalogue items)
    {
        JsonElement root = DataJson.Parse(json, "galhack.power");
        static PowerState State(string name, string of) => Enum.TryParse(name, true, out PowerState s) ? s : throw new InvalidDataException($"power.json: '{of}' names an unknown state '{name}'");
        var draw = new Dictionary<string, (PowerState, double)[]>(StringComparer.Ordinal);
        foreach (JsonProperty f in root.GetProperty("draw").EnumerateObject())
            draw[f.Name] = f.Value.EnumerateObject().Select(p => (State(p.Name, f.Name), p.Value.GetDouble())).ToArray();
        var drives = new Dictionary<string, DriveFuel>(StringComparer.Ordinal);
        foreach (JsonProperty d in root.GetProperty("drives").EnumerateObject())
        {
            string fuel = DataJson.Str(d.Value, "fuel");
            if (!items.Has(fuel)) throw new InvalidDataException($"power.json: drive '{d.Name}' burns an unknown item '{fuel}'");
            var reach = new Dictionary<string, double>(StringComparer.Ordinal);
            if (d.Value.TryGetProperty("reach", out JsonElement r))
                foreach (JsonProperty b in r.EnumerateObject()) reach[b.Name] = b.Value.GetDouble();
            var spools = new Dictionary<string, double>(StringComparer.Ordinal);
            if (d.Value.TryGetProperty("spools", out JsonElement sp))
                foreach (JsonProperty b in sp.EnumerateObject()) spools[b.Name] = b.Value.GetDouble();
            drives[d.Name] = new DriveFuel(fuel, DataJson.Num(d.Value, "per"), DataJson.Str(d.Value, "unit"), DataJson.Num(d.Value, "spool"), reach, spools);
        }
        JsonElement shield = root.GetProperty("shield");
        var shields = new Dictionary<string, ShieldBlock>(StringComparer.Ordinal);
        foreach (JsonProperty b in shield.GetProperty("blocks").EnumerateObject())
            shields[b.Name] = new ShieldBlock(DataJson.Num(b.Value, "hp"), DataJson.Num(b.Value, "recharge"), DataJson.Num(b.Value, "shieldReach"));
        return new PowerRules
        {
            FuelUnitMJ = DataJson.Num(root, "fuelUnitMJ"),
            LeakPerHour = DataJson.Num(root, "leakPerHour"),
            BrownoutEnds = DataJson.Num(root, "brownoutEnds"),
            Draw = draw,
            First = root.GetProperty("first").EnumerateArray().Select(e => State(e.GetString(), "first")).ToHashSet(),
            Drives = drives,
            ShieldFuel = items.Has(DataJson.Str(shield, "fuel")) ? DataJson.Str(shield, "fuel") : throw new InvalidDataException("power.json: the shield burns an unknown item"),
            ShieldFoldPerHp = DataJson.Num(shield, "foldPerHp"),
            ShieldAcross = DataJson.Num(shield, "across"),
            ShieldGrowSeconds = DataJson.Num(shield, "grow"),
            Shields = shields,
            SolarCloudCut = DataJson.Num(root.GetProperty("solar"), "cloudCut"),
            SendSeconds = DataJson.Num(root, "send"),
            Fuels = items.Items.Where(i => i.FuelUnits > 0).OrderBy(i => i.FuelUnits / i.VolumeSu).ThenBy(i => i.FuelUnits).ToList(),
        };
    }
}

/// <summary>
/// One structure's live power (design section 13, T4.11): a capacitor bank (its core's meagre charge and its capacitor
/// blocks'), solar panels and generators that top it up (the sun first, then fuel burnt from core storage, up to their
/// output), and every device drawing from the bank, never straight from a generator, by what it is doing right now. The
/// bank gives out at most its output (<see cref="BankMW"/>), so a core alone keeps lights on but lifts nothing. Generators
/// fill what the bank lacks and pause once it is full until a device draws again, so the burn follows the load; the bank
/// leaks all the while. Its shield and its drives are in StructurePower.Shield.cs.
/// Short of power, what holds it up comes off the top, with its core's gravity, its Life Support and its lights
/// (<see cref="Held"/>), and every other device gets the same share of the rest (<see cref="Supply"/>). A bank run to nothing browns
/// out (<see cref="Brownout"/>): everything stops until it is filled a little again, and for good with nothing making power.
/// Whoever holds the structure says what its devices are doing: what is asked of each, never what it got.
/// </summary>
public sealed partial class StructurePower
{
    readonly PowerRules _rules;
    readonly Structure _s;
    readonly SharedStorage _storage;
    readonly List<Load> _loads = new();
    readonly HashSet<string> _functions = new(StringComparer.Ordinal);
    int _version = -1;
    double _extra;

    readonly record struct Load(Int3 Cell, Block Block, double Mw, (PowerState State, double Share, bool First)[] Rule);

    public StructurePower(PowerRules rules, Structure structure, SharedStorage storage)
    {
        _rules = rules;
        _s = structure;
        _storage = storage;
    }

    public PowerRules Rules => _rules;

    /// <summary>The bank's charge, MJ.</summary>
    public double ChargeMJ { get; set; }

    /// <summary>The bank: its core's charge and its capacitors' (none without a core).</summary>
    public double CapacityMJ { get { Refresh(); return _bankMJ; } }

    /// <summary>The functions with a broken device aboard: one with none that works says BROKEN, not NOT FITTED.</summary>
    readonly HashSet<string> _broken = new(StringComparer.Ordinal);

    /// <summary>The most the bank gives out at once, MW: each block's charge over the seconds it gives it out in, summed.</summary>
    public double BankMW { get { Refresh(); return _bankMW; } }
    double _bankMJ, _bankMW;

    /// <summary>The generators wait: the bank came to full, and nothing has drawn on it since.</summary>
    public bool GeneratorsPaused { get; private set; }

    /// <summary>What the generators can give, MW.</summary>
    public double GeneratorMW { get { Refresh(); return _generators; } }
    double _generators, _solar;

    /// <summary>What the solar panels give in full sun, MW, and now: by <see cref="Sun"/>, the share of full sun on them (the holder sets it).</summary>
    public double SolarMW { get { Refresh(); return _solar; } }
    public double SolarNowMW => SolarMW * Sun;
    public double Sun { get; set; }

    /// <summary>What it can give each tick without its capacitor, MW: its generators and the sun on its panels.</summary>
    public double SupplyMW => GeneratorMW + SolarNowMW;

    /// <summary>Last tick: what the devices asked for, and what the generators gave, MW.</summary>
    public double DrawMW { get; private set; }
    public double OutputMW { get; private set; }

    /// <summary>Last tick: the draw against what the generators and the sun can give (over 1, the capacitor drains; infinite with a draw and neither).</summary>
    public double Usage => DrawMW <= 1e-12 ? 0 : SupplyMW > 0 ? DrawMW / SupplyMW : double.PositiveInfinity;

    /// <summary>Last tick: power to give, a charge in its bank or something making it (the sun, or a generator with fuel), and not browned out.</summary>
    public bool Live { get; private set; }

    /// <summary>
    /// Its bank ran to nothing with devices drawing: none gets any power, however much is being made, until the bank holds power.json's
    /// "brownoutEnds" of its charge again (owner, 17 Dec).
    /// </summary>
    public bool Brownout { get; private set; }

    /// <summary>Its bank holds less than a brownout ends at: its readings show red (owner, 17 Dec).</summary>
    public bool Low => ChargeMJ < CapacityMJ * _rules.BrownoutEnds;

    /// <summary>Last tick: the share met of what is paid first, power.json's "first" (1 with none drawn and power to give, 0 with none).</summary>
    public double Held { get; private set; }

    /// <summary>Last tick: the share met of everything else, out of what was left (1 with none drawn and power to give, 0 with none).</summary>
    public double Supply { get; private set; }

    /// <summary>Last tick, some device got less than it asked for.</summary>
    public bool Short => Held < 1 - 1e-9 || Supply < 1 - 1e-9;

    /// <summary>It has power, and its bank gives out enough at once to run a block that draws so much, MW (a core's own charge never runs its gravity).</summary>
    public bool Runs(double mw) => Live && BankMW >= mw - 1e-12;

    /// <summary>The fuel item a generator is burning now, or null, and the units left in it.</summary>
    public string Burning { get; private set; }
    public double BurningUnits { get; set; }

    /// <summary>The fuel items its generators have taken from core storage since it stood up (a jump's ledger allows for what they took meanwhile).</summary>
    public int FuelTaken { get; private set; }

    /// <summary>Generator fuel left: in core storage, and what is left of the item burning.</summary>
    public double FuelUnits
    {
        get
        {
            double n = BurningUnits;
            foreach (ItemDef f in _rules.Fuels) n += (double)f.FuelUnits * _storage.Count(f.Id);
            return n;
        }
    }

    /// <summary>How long the fuel and the charge last at the last tick's draw (a brownout's: the draw it cut), the sun's share met first, s (infinite when the sun covers it).</summary>
    public double SecondsLeft => _asked - SolarNowMW <= 1e-9 ? double.PositiveInfinity
        : ((GeneratorMW > 0 ? FuelUnits * _rules.FuelUnitMJ : 0) + ChargeMJ) / (_asked - SolarNowMW);
    double _asked;

    /// <summary>Power drawn from outside its blocks this tick (a force field), MW.</summary>
    public void AddLoad(double mw) => _extra += mw;

    /// <summary>What a send (a teleporter's, a healing booth's heal) of a block of so much power costs (power.json "send"): its power, MW, for the send's seconds, MJ.</summary>
    public double SendMJ(double mw) => mw * _rules.SendSeconds;

    /// <summary>The bank can pay a send of a block of so much power now: it holds the energy and gives out that power.</summary>
    public bool CanSend(double mw) => !Brownout && mw <= BankMW + 1e-12 && ChargeMJ >= SendMJ(mw) - 1e-12;

    /// <summary>A teleporter's send (power.json "send"), paid at once off the bank (<see cref="Pay"/>), or false when it can't (<see cref="CanSend"/>).</summary>
    public bool Send(double mw) => CanSend(mw) && Pay(SendMJ(mw));

    /// <summary>
    /// So much energy, MJ, paid at once off the bank (a send, a booth's heal, a gun's shot): all of it, or nothing taken and false with less charge than
    /// that. Nothing else pays it: the generators and the sun only refill the bank after.
    /// </summary>
    public bool Pay(double mj)
    {
        if (Brownout || ChargeMJ < mj - 1e-12) return false;
        ChargeMJ = Math.Max(0, ChargeMJ - mj);
        GeneratorsPaused = false; // drawn on: they run again
        return true;
    }

    /// <summary>A drive's reach for one jump (AU or LY, per its rule): what the jump fuel in core storage takes it, no further than its best block jumps; null if none is fitted.</summary>
    public (double Reach, string Unit)? Range(string function)
    {
        Refresh();
        if (!_functions.Contains(function) || !_rules.Drives.TryGetValue(function, out DriveFuel d)) return null;
        return (Math.Min(_storage.Count(d.Item) / d.Per, JumpReach(function)), d.Unit);
    }

    /// <summary>The farthest one jump of a drive goes, its fuel aside: its best fitted block's reach (infinite for a drive with none, or none fitted).</summary>
    public double JumpReach(string function)
    {
        Refresh();
        if (!_rules.Drives.TryGetValue(function, out DriveFuel d) || d.Reach.Count == 0) return double.PositiveInfinity;
        double best = 0;
        foreach (string id in _blockIds)
            if (d.Reach.TryGetValue(id, out double r)) best = Math.Max(best, r);
        return best > 0 ? best : double.PositiveInfinity;
    }

    readonly HashSet<string> _blockIds = new(StringComparer.Ordinal);

    /// <summary>A drive's spool, s: its quickest fitted block's (<see cref="DriveFuel.Spools"/>), else the drive's own.</summary>
    public double SpoolSeconds(string function)
    {
        Refresh();
        DriveFuel d = _rules.Drives[function];
        double best = double.PositiveInfinity;
        foreach (string id in _blockIds)
            if (d.Spools.TryGetValue(id, out double s)) best = Math.Min(best, s);
        return double.IsPositiveInfinity(best) ? d.Spool : best;
    }

    /// <summary>Is a working block of this id fitted?</summary>
    public bool Fitted(string blockId)
    {
        Refresh();
        return _blockIds.Contains(blockId);
    }

    /// <summary>
    /// One tick. <paramref name="on"/>: the structure's power switch (off, nothing draws and nothing is made).
    /// <paramref name="free"/>: Creative's rule, generators run without burning fuel. <paramref name="doing"/> says
    /// what a device is doing, 0 to 1, in a state its function draws in.
    /// </summary>
    public void Tick(double dt, bool on, bool free, Func<PowerState, Int3, Block, double> doing)
    {
        Refresh();
        if (!Low) Brownout = false;
        bool runs = on && !Brownout;
        DueShields(runs);
        double first = 0, rest = 0;
        if (runs)
        {
            foreach (Load l in _loads)
                foreach (var (state, part, ahead) in l.Rule)
                {
                    double asked = l.Mw * part * Math.Clamp(doing(state, l.Cell, l.Block), 0, 1);
                    if (ahead) first += asked;
                    else rest += asked;
                }
            rest += _extra;
        }
        _extra = 0;
        double cap = CapacityMJ, need = (first + rest) * dt, drawn = Math.Min(need, BankMW * dt), made = 0;
        // The leak, all the while; then the sun, then the generators, fill what the draw takes and the bank lacks, up to their output.
        ChargeMJ = Math.Max(0, Math.Min(ChargeMJ, cap) - cap * _rules.LeakPerHour * dt / 3600);
        if (need > 1e-12) GeneratorsPaused = false; // a device draws on it: they run again
        if (on) made = Math.Min(SolarNowMW * dt, drawn + cap - ChargeMJ);
        if (on && _generators > 0 && !GeneratorsPaused)
        {
            double want = Math.Min(_generators * dt, drawn + cap - ChargeMJ - made);
            made += free ? want : Burn(want);
        }
        // Every device draws from the bank, never past its output.
        double given = Math.Min(drawn, ChargeMJ + made);
        ChargeMJ = Math.Min(cap, ChargeMJ + made - given);
        if (cap > 0 && ChargeMJ >= cap - 1e-9) GeneratorsPaused = true;
        DrawMW = first + rest;
        if (runs || !on) _asked = DrawMW;
        OutputMW = dt > 0 ? made / dt : 0;
        Live = runs && cap > 0 && (ChargeMJ > 1e-9 || SolarNowMW > 1e-12 || _generators > 0 && (free || BurningUnits > 1e-9 || HasFuel()));
        // What is paid first comes off the top; everything else shares what is left.
        double held = Math.Min(first * dt, given);
        double Met(double want, double got) => !Live ? 0 : want > 1e-12 ? Math.Min(1, got / want) : 1;
        Held = Met(first * dt, held);
        Supply = Met(rest * dt, given - held);
        TickShield(dt);
        TickDrive(dt, runs);
        Brownout |= need > 1e-12 && ChargeMJ <= 1e-9; // (from the next tick: what this one gave still counts, a drive's last of its spool too)
    }

    bool HasFuel()
    {
        foreach (ItemDef f in _rules.Fuels)
            if (_storage.Count(f.Id) > 0) return true;
        return false;
    }

    /// <summary>Burns fuel for so much energy, MJ, taking whole items from core storage as it goes; returns what it got.</summary>
    double Burn(double mj)
    {
        double units = mj / _rules.FuelUnitMJ, got = 0;
        while (units - got > 1e-12)
        {
            if (BurningUnits <= 1e-12)
            {
                ItemDef next = null;
                foreach (ItemDef f in _rules.Fuels)
                    if (_storage.Count(f.Id) > 0) { next = f; break; }
                if (next == null || _storage.Remove(next.Id, 1) == 0) { Burning = null; break; }
                FuelTaken++;
                BurningUnits += next.FuelUnits;
                Burning = next.Id;
            }
            double take = Math.Min(BurningUnits, units - got);
            BurningUnits -= take;
            got += take;
        }
        return got * _rules.FuelUnitMJ;
    }

    /// <summary>Counts its devices now, and not at the first look at its figures: a wreck's making ends with it (<see cref="Lock"/> writes on their records).</summary>
    public void Count() => Refresh();

    /// <summary>The devices that draw (a rule for their function and a power to draw), the generators' and panels' output and the shield's figures, again when the build changes.</summary>
    void Refresh()
    {
        if (_version == _s.Version) return;
        _version = _s.Version;
        _loads.Clear();
        _functions.Clear();
        _blockIds.Clear();
        _broken.Clear();
        double bank = _bankMJ, charge = ChargeMJ;
        _generators = _solar = _bankMJ = _bankMW = 0;
        var shields = new List<(Int3, Block, ShieldBlock)>();
        foreach (var (cell, b) in _s.Devices())
        {
            BlockType t = _s.TypeOf(b);
            if (t.Charge > 0) Lock(cell, b, bank > 0 ? charge * t.Charge / bank : 0);
            if (b.Broken) // does nothing, draws nothing
            {
                _broken.Add(t.Function);
                continue;
            }
            _functions.Add(t.Function);
            _blockIds.Add(t.Id);
            if (_s.Core != null) (_bankMJ, _bankMW) = (_bankMJ + t.Charge, _bankMW + t.GivesMW);
            if (_rules.Shields.TryGetValue(t.Id, out ShieldBlock sb)) shields.Add((cell, b, sb));
            if (t.Power > 0 && t.Function == "solar") _solar += t.Power;
            else if (t.Power > 0) _generators += t.Power;
            else if (t.Power < 0 && _rules.Draw.TryGetValue(t.Function, out var rule)) _loads.Add(new Load(cell, b, -t.Power, rule.Select(r => (r.State, r.Share, _rules.First.Contains(r.State))).ToArray()));
        }
        RefreshShields(shields);
    }

    /// <summary>A capacitor just broken keeps its share of the bank's charge locked in it (owner, 16 Dec), and one just mended gives it back; its block's record holds it meanwhile.</summary>
    void Lock(Int3 cell, in Block b, double share)
    {
        BlockRecord record = _s.RecordAt(cell);
        if (record.Broke is not Breakage broke || b.Broken == broke.Charge is not null) return;
        ChargeMJ = Math.Max(0, ChargeMJ + (b.Broken ? -share : broke.Charge.Value));
        _s.SetRecord(cell, record with { Broke = b.Broken ? broke with { Charge = share } : null });
    }
}
