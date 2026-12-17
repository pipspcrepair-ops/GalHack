using System;
using System.Linq;
using GalHack.Structures;

namespace GalHack.Items.Bridge;

/// <summary>
/// A structure's shield and its jump drives, on its power (design section 13). The shield takes hits before the hull;
/// it holds on a trickle of power, and refills on its generators' full draw plus dribbles of fold crystal from core
/// storage, under fire or not. Switched off, or with no power, it is down; shot to nothing, its generators break. A drive
/// spools on its block's power, then burns its jump fuel from core storage; shields must be down to jump.
/// </summary>
public sealed partial class StructurePower
{
    double _shieldRecharge, _foldOwed;

    /// <summary>The shield's hit points now and at most (its shield blocks' sum).</summary>
    public double ShieldHp { get; set; }
    public double ShieldMaxHp { get; private set; }

    /// <summary>The shield's switch (the chair bar's SHIELD toggle; the holder sets it each tick).</summary>
    public bool ShieldsOn { get; set; } = true;

    /// <summary>Holding: switched on with hit points left.</summary>
    public bool ShieldUp => ShieldsOn && ShieldHp > 0;

    /// <summary>This tick, refilling: switched on, short of its most, and fold crystal in core storage.</summary>
    public bool ShieldRecharging { get; private set; }

    bool RechargeDue()
    {
        Refresh();
        return ShieldsOn && ShieldMaxHp > 0 && ShieldHp < ShieldMaxHp && _storage.Count(_rules.ShieldFuel) > 0;
    }

    /// <summary>
    /// A hit on the structure: the shield, while up, takes what it can of it. Returns what is left for the hull. One that takes it to
    /// nothing breaks every shield generator at work, which share its points (owner, 16 Dec); nothing else that brings a shield down does
    /// (a generator shot to a quarter of its health breaks by itself, as any device does).
    /// </summary>
    public double Absorb(double amount)
    {
        if (!ShieldUp || amount <= 0) return amount;
        double taken = Math.Min(ShieldHp, amount);
        ShieldHp -= taken;
        if (ShieldHp <= 0)
            foreach (Int3 cell in _s.Devices().Where(b => _rules.Shields.ContainsKey(_s.TypeOf(b.block).Id)).Select(b => b.pos).ToList()) _s.Break(cell);
        return amount - taken;
    }

    void TickShield(double dt, bool on)
    {
        if (!Live || !ShieldsOn || ShieldMaxHp <= 0) // (a short share only stops it building)
        {
            ShieldHp = 0; // down: it builds up again from nothing
            return;
        }
        ShieldHp = Math.Min(ShieldHp, ShieldMaxHp);
        if (!ShieldRecharging) return;
        double gain = Math.Min(ShieldMaxHp - ShieldHp, _shieldRecharge * Supply * dt);
        _foldOwed += gain * _rules.ShieldFoldPerHp;
        while (_foldOwed >= 1 && _storage.Remove(_rules.ShieldFuel, 1) > 0) _foldOwed -= 1;
        ShieldHp += gain;
    }

    // ---- Drives ---------------------------------------------------------------------------------

    double _jump;

    /// <summary>The drive spooling now (its function), or null, and its seconds left at full power.</summary>
    public string Spooling { get; private set; }
    public double SpoolLeft { get; private set; }

    /// <summary>The last jump made: the drive, how far (AU or LY), and the fuel items it burnt.</summary>
    public (string Function, double Distance, int Burnt)? LastJump { get; private set; }

    /// <summary>A jump made: the drive's function and how far. Whoever holds the structure moves it.</summary>
    public event Action<string, double> Jumped;

    /// <summary>Is a drive of this function spooling (its blocks draw)?</summary>
    public bool Engaged(string function) => Spooling == function;

    /// <summary>
    /// Starts a drive spooling for a jump of so far (AU or LY). Null when it starts; else what stops it, as the console
    /// shows it: NOT FITTED, BROKEN, SPOOLING, SHIELDS UP, or what <see cref="JumpFault"/> says. A refusal draws nothing.
    /// </summary>
    public string Engage(string function, double distance)
    {
        if (Missing(function) is string missing) return missing;
        if (Spooling != null) return "SPOOLING";
        if (ShieldUp) return "SHIELDS UP";
        if (JumpFault(function, distance) is string far) return far;
        (Spooling, SpoolLeft, _jump) = (function, _rules.Drives[function].Spool, distance);
        return null;
    }

    /// <summary>Why there is no drive of this function to use: NOT FITTED, or BROKEN with none aboard that works; null with one.</summary>
    public string Missing(string function)
    {
        Refresh();
        return _functions.Contains(function) ? null : _broken.Contains(function) ? "BROKEN" : "NOT FITTED";
    }

    /// <summary>
    /// Whether a drive can make a jump of so far (AU or LY) now: OUT OF RANGE past what one jump of its best block goes, NO FUEL with
    /// less in core storage than the jump burns, NO POWER with none to give, NO CHARGE with less in its bank than its whole spool
    /// takes (<see cref="SpoolMJ"/>), else null. The one answer for the console, the map and the spool; the gauge
    /// (<see cref="Range"/>) shows the reach it allows.
    /// </summary>
    public string JumpFault(string function, double distance)
    {
        if (Missing(function) is string missing) return missing;
        if (Range(function) is not { } range) return "NOT FITTED";
        if (JumpReach(function) < distance) return "OUT OF RANGE";
        if (range.Reach < distance) return "NO FUEL";
        if (!Live) return "NO POWER";
        return ChargeMJ < SpoolMJ(function) - 1e-9 ? "NO CHARGE" : null;
    }

    /// <summary>The charge a drive's whole spool takes, MJ: what every fitted block of it draws, for its spool's seconds.</summary>
    public double SpoolMJ(string function)
    {
        Refresh();
        double mw = 0;
        foreach (Load l in _loads)
            if (_s.TypeOf(l.Block).Function == function) mw += l.Mw;
        return mw * _rules.Drives[function].Spool;
    }

    /// <summary>Calls a spooling drive off: it winds down and nothing burns.</summary>
    public void Disengage() => Spooling = null;

    /// <summary>The spool's share done, 0 to 1 (0 with nothing spooling).</summary>
    public double SpoolShare => Spooling == null ? 0 : Math.Clamp(1 - SpoolLeft / _rules.Drives[Spooling].Spool, 0, 1);

    void TickDrive(double dt, bool on)
    {
        if (Spooling == null) return;
        if (!on || Missing(Spooling) != null)
        {
            Spooling = null; // power off, or its last drive broken or gone: the spool winds down and nothing burns
            return;
        }
        SpoolLeft -= dt * Supply;
        if (SpoolLeft > 0) return;
        DriveFuel d = _rules.Drives[Spooling];
        int burnt = _storage.Remove(d.Item, d.Burn(_jump));
        string function = Spooling;
        Spooling = null;
        LastJump = (function, _jump, burnt);
        Jumped?.Invoke(function, _jump);
    }
}
