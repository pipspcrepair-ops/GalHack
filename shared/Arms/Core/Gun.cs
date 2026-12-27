using System;
using System.Collections.Generic;

namespace GalHack.Arms;

/// <summary>What a gun just did, for its sound and its look.</summary>
public enum GunEvent { Fired, Dry, Pumped, ReloadStarted, ReloadRound, Reloaded, Stage, ModeChanged, Building }

/// <summary>
/// One weapon in someone's hands: what is loaded, the cooldown, the reload, the pump, the burst
/// and the charge. It never touches the world: each tick it says how many shots go (and at what
/// charge stage), and the shooter fires them. Ammo comes through <see cref="Take"/> (an item at a
/// time), whose owner decides where from: the player first, then the gun's origin, then the
/// nearest container in range. Rounds left over from an item stay with the gun (a box of 30
/// opened for a magazine of 12 keeps 18 loose), by ammo type, so switching shells loses nothing.
/// No wear and no jamming, ever.
/// </summary>
public sealed class Gun
{
    public readonly WeaponDef Base;
    public int ModeIndex { get; private set; }
    public WeaponDef Def => Base.Modes[ModeIndex];

    /// <summary>Rounds in the magazine, and which ammo they are.</summary>
    public int Loaded { get; private set; }
    public string LoadedAmmo { get; private set; }

    public float Cooldown { get; private set; }
    public float ReloadLeft { get; private set; }
    public float PumpLeft { get; private set; }
    public float ChargeTime { get; private set; }
    public bool Charging { get; private set; }
    public int BurstLeft { get; private set; }
    /// <summary>Rounds fired so far in the burst under way, for a row with a pause between bursts (<see cref="WeaponDef.Pause"/>).</summary>
    public int InBurst { get; private set; }
    /// <summary>Seconds left of a shot building at the muzzle before it leaves (<see cref="WeaponDef.Lead"/>), 0 when none is.</summary>
    public float BuildLeft { get; private set; }
    public int ShotsFired { get; private set; }
    public bool Reloading => ReloadLeft > 0f;
    /// <summary>The reload under way ends as <see cref="ReloadLeft"/> runs out: the whole magazine at once, or the last round of a gun loaded round by round.</summary>
    public bool LastLoad { get; private set; }

    /// <summary>Takes up to n ammo items of an id from wherever the owner keeps them; returns how many it got.</summary>
    public Func<string, int, int> Take = (_, _) => 0;
    /// <summary>How many ammo items of an id are within reach (to know a reload can start).</summary>
    public Func<string, int> Available = _ => 0;
    /// <summary>Rounds an ammo item gives when the weapon doesn't say (the item's own count).</summary>
    public Func<string, int> RoundsOf = _ => 1;

    /// <summary>Pays for one shot before it goes (a mounted gun's, off its structure's bank). False, and it doesn't go: no round used, nothing fired.</summary>
    public Func<bool> Pay = () => true;

    public event Action<GunEvent, int> Did;

    readonly Dictionary<string, int> _loose = new(StringComparer.Ordinal);
    bool _wasHeld;
    float _sinceShot = float.MaxValue;

    public Gun(WeaponDef def) => Base = def.Base ?? def;

    /// <summary>Loose rounds of an ammo kept with the gun.</summary>
    public int Loose(string ammo) => _loose.TryGetValue(ammo, out int n) ? n : 0;

    /// <summary>Rounds that one item of this mode's ammo gives.</summary>
    public int PerItem => Def.PerItem > 0 ? Def.PerItem : Math.Max(1, RoundsOf(Def.Ammo));

    /// <summary>Rounds ready to load: loose ones plus everything in reach.</summary>
    public int Reserve => Loose(Def.Ammo) + Available(Def.Ammo) * PerItem;

    /// <summary>The charge stage reached so far (0 until the first stage is full).</summary>
    public int Stage => Def.Charge == null ? 0 : Math.Min(Def.Charge.Stages, (int)(ChargeTime / Math.Max(0.01f, Def.Charge.Seconds)));

    /// <summary>Steps to the next fire mode or shell type. A different ammo goes back loose and the new one loads.</summary>
    public void NextMode()
    {
        if (Base.Modes.Count < 2) return;
        string before = Def.Ammo;
        ModeIndex = (ModeIndex + 1) % Base.Modes.Count;
        Charging = false;
        ChargeTime = 0f;
        BurstLeft = 0;
        if (Def.Ammo != before && Loaded > 0)
        {
            _loose[LoadedAmmo ?? before] = Loose(LoadedAmmo ?? before) + Loaded;
            Loaded = 0;
        }
        Did?.Invoke(GunEvent.ModeChanged, ModeIndex);
        if (Loaded == 0) StartReload();
    }

    /// <summary>Starts a reload if there is room and anything to load.</summary>
    public bool StartReload()
    {
        if (Reloading || Loaded >= Def.Magazine || Reserve <= 0) return false;
        Load();
        Charging = false;
        InBurst = 0;
        BuildLeft = 0f;
        ChargeTime = 0f;
        Did?.Invoke(GunEvent.ReloadStarted, 0);
        return true;
    }

    void Load()
    {
        ReloadLeft = Def.Reload;
        LastLoad = !Def.ReloadEach || Loaded + 1 >= Def.Magazine || Reserve <= 1;
    }

    /// <summary>
    /// One tick with the trigger held or not (<paramref name="pressed"/> on the tick it went down).
    /// Returns how many shots go now; <paramref name="stage"/> is the charge stage for a charged one.
    /// </summary>
    public int Tick(float dt, bool held, bool pressed, out int stage)
    {
        stage = 0;
        bool released = _wasHeld && !held;
        _wasHeld = held;
        WeaponDef d = Def;
        if (Cooldown > 0f) Cooldown -= dt;
        _sinceShot += dt;
        if (PumpLeft > 0f && (PumpLeft -= dt) <= 0f) Did?.Invoke(GunEvent.Pumped, 0);

        if (Reloading)
        {
            // Shells go in one at a time, and a pull of the trigger with any in fires.
            if (d.ReloadEach && pressed && Loaded > 0) ReloadLeft = 0f;
            else
            {
                ReloadLeft -= dt;
                if (ReloadLeft > 0f) return 0;
                if (d.ReloadEach)
                {
                    if (Fill(1) > 0) Did?.Invoke(GunEvent.ReloadRound, Loaded);
                    if (Loaded < d.Magazine && Reserve > 0) { Load(); return 0; }
                }
                else Fill(d.Magazine - Loaded);
                ReloadLeft = 0f;
                Did?.Invoke(GunEvent.Reloaded, Loaded);
                return 0;
            }
        }

        if (Loaded <= 0)
        {
            if (pressed && !StartReload()) Did?.Invoke(GunEvent.Dry, 0);
            BurstLeft = 0;
            Charging = false;
            return 0;
        }
        if (PumpLeft > 0f) return 0;

        int shots = 0;
        switch (d.Trigger)
        {
            case Trigger.Semi:
            case Trigger.Pump:
                if (pressed && Cooldown <= 0f) shots = 1;
                break;
            case Trigger.Auto:
                if (d.Lead > 0f)
                {
                    // Each shot is seen building first (the plasma's glow and hum), then goes, held or not: the turret is committed.
                    // The build is inside the cycle, so shot to shot is still its rpm's.
                    if (BuildLeft <= 0f && held && Cooldown <= 0f)
                    {
                        BuildLeft = d.Lead;
                        Did?.Invoke(GunEvent.Building, 0);
                    }
                    if (BuildLeft > 0f && (BuildLeft -= dt) <= 0f)
                    {
                        BuildLeft = 0f;
                        if (!Pay()) break;
                        shots = 1;
                        Cooldown = MathF.Min(Cooldown, 0f) - d.Lead; // Shoot() below adds the shot's seconds, less the build already spent
                    }
                    break;
                }
                // A burst left part-fired starts afresh once a whole pause has gone by since its last round.
                if (d.Pause > 0f && InBurst > 0 && _sinceShot >= d.Pause) InBurst = 0;
                while (held && Cooldown <= 0f && Loaded - shots > 0 && shots < 8 && Pay())
                {
                    shots++;
                    Cooldown += d.SecondsPerShot;
                    // A burst's last round: the pause till the next burst's first, in place of the gap inside one.
                    if (d.Pause > 0f && ++InBurst >= d.Burst)
                    {
                        InBurst = 0;
                        Cooldown += d.Pause - d.SecondsPerShot;
                    }
                }
                if (shots > 0) Cooldown -= d.SecondsPerShot; // Shoot() below adds the last one back
                break;
            case Trigger.Hold:
                // A cone burns while held, a tick at a time.
                float every = d.Cone != null ? 1f / Math.Max(1f, d.Cone.Ticks) : d.SecondsPerShot;
                while (held && Cooldown <= 0f && Loaded - shots > 0 && shots < 8 && Pay())
                {
                    shots++;
                    Cooldown += every;
                }
                if (shots > 0)
                {
                    Loaded -= shots;
                    ShotsFired += shots;
                    LoadedAmmo = d.Ammo;
                    Did?.Invoke(GunEvent.Fired, shots);
                    if (Loaded <= 0) StartReload();
                }
                return shots;
            case Trigger.Burst:
                if (pressed && Cooldown <= 0f && BurstLeft == 0) BurstLeft = d.Burst;
                if (BurstLeft > 0 && Cooldown <= 0f)
                {
                    shots = 1;
                    BurstLeft--;
                }
                break;
            case Trigger.Charge:
                if (pressed && Cooldown <= 0f) { Charging = true; ChargeTime = 0f; }
                if (Charging && held)
                {
                    int before = Stage;
                    ChargeTime += dt;
                    if (Stage > before) Did?.Invoke(GunEvent.Stage, Stage);
                }
                if (Charging && released)
                {
                    stage = Stage;
                    shots = 1;
                    Charging = false;
                    ChargeTime = 0f;
                }
                break;
        }
        if (shots <= 0 || d.Trigger != Trigger.Auto && !Pay()) return 0;
        Shoot(shots, d);
        if (d.Trigger == Trigger.Charge) return shots; // stage already set
        return shots;
    }

    /// <summary>A shot building at its muzzle is lost (the gun switched off, broken or without power before it left).</summary>
    public void Lose() => BuildLeft = 0f;

    void Shoot(int shots, WeaponDef d)
    {
        Loaded -= shots;
        LoadedAmmo = d.Ammo;
        ShotsFired += shots;
        _sinceShot = 0f;
        if (d.Trigger != Trigger.Auto) Cooldown = d.SecondsPerShot;
        else Cooldown += d.SecondsPerShot;
        if (Cooldown < 0f) Cooldown = d.SecondsPerShot * 0.5f;
        if (d.Pump > 0f) PumpLeft = d.Pump;
        Did?.Invoke(GunEvent.Fired, shots);
        if (Loaded <= 0)
        {
            BurstLeft = 0;
            StartReload();
        }
    }

    /// <summary>Loads up to n rounds of this mode's ammo, loose ones first, then an item at a time. Returns how many went in.</summary>
    int Fill(int n)
    {
        string ammo = Def.Ammo;
        int got = 0;
        while (got < n)
        {
            int loose = Loose(ammo);
            if (loose == 0)
            {
                if (Take(ammo, 1) <= 0) break;
                loose = PerItem;
            }
            int use = Math.Min(loose, n - got);
            got += use;
            _loose[ammo] = loose - use;
        }
        Loaded += got;
        if (got > 0) LoadedAmmo = ammo;
        return got;
    }

    /// <summary>Fills the magazine at once (a gun found loaded, tests).</summary>
    public void LoadNow()
    {
        ReloadLeft = 0f;
        Fill(Def.Magazine - Loaded);
    }
}
