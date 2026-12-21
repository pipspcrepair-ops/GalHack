using System;
using System.Collections.Generic;
using System.Numerics;
using GalHack.Structures;

namespace GalHack.Items.Bridge;

/// <summary>
/// A structure's shields and its jump drives, on its power (design sections 13 and 15). Each shield generator throws its own bubble
/// (<see cref="ShieldBubble"/>) with its own hit points, which takes hits before what is inside it; it holds on a trickle of power, and
/// refills on its generator's full draw plus dribbles of fold crystal from core storage, under fire or not. Switched off, or with no
/// power, it is down; shot to nothing, its generator breaks. A drive spools on its block's power, then burns its jump fuel from core
/// storage; shields must be down to jump.
/// </summary>
public sealed partial class StructurePower
{
    double _foldOwed;
    ShieldBubble[] _bubbles = Array.Empty<ShieldBubble>();

    /// <summary>The bubble of each shield generator that works, up or not.</summary>
    public IReadOnlyList<ShieldBubble> Bubbles { get { Refresh(); return _bubbles; } }

    /// <summary>The bubble of the generator at an anchor cell, or null.</summary>
    public ShieldBubble BubbleAt(Int3 cell)
    {
        Refresh();
        foreach (ShieldBubble b in _bubbles)
            if (b.Cell == cell) return b;
        return null;
    }

    /// <summary>All its bubbles' hit points now (set by tests alone: every bubble stands whole with its share of so many), and at most.</summary>
    public double ShieldHp
    {
        get
        {
            double n = 0;
            foreach (ShieldBubble b in _bubbles) n += b.Hp;
            return n;
        }
        set
        {
            double share = ShieldMaxHp > 0 ? value / ShieldMaxHp : 0;
            foreach (ShieldBubble b in _bubbles) (b.Hp, b.Grown) = (b.Block.Hp * share, share > 0 ? 1 : 0);
        }
    }
    public double ShieldMaxHp
    {
        get
        {
            double n = 0;
            foreach (ShieldBubble b in Bubbles) n += b.Block.Hp;
            return n;
        }
    }

    /// <summary>The shields' switch (the chair bar's SHIELD toggle; the holder sets it each tick).</summary>
    public bool ShieldsOn { get; set; } = true;

    /// <summary>Any of them holding: switched on with hit points left.</summary>
    public bool ShieldUp => ShieldsOn && ShieldHp > 0;

    /// <summary>This tick, any of them refilling: switched on, short of its most, and fold crystal in core storage.</summary>
    public bool ShieldRecharging { get; private set; }

    /// <summary>Which bubbles refill this tick.</summary>
    void DueShields(bool runs)
    {
        bool any = runs && ShieldsOn && _storage.Count(_rules.ShieldFuel) > 0;
        ShieldRecharging = false;
        foreach (ShieldBubble b in _bubbles) ShieldRecharging |= b.Recharging = any && b.Hp < b.Block.Hp;
    }

    /// <summary>
    /// A hit on one of its bubbles, which takes what it can of it. Returns what is left, for what is inside. One that takes it to nothing
    /// breaks its generator (owner, 16 Dec), and no other: the rest of the structure's bubbles hold. Nothing else that brings a bubble down
    /// does (a generator shot to a quarter of its health breaks by itself, as any device does).
    /// </summary>
    public double Absorb(ShieldBubble b, double amount)
    {
        if (!ShieldsOn || !b.Up || amount <= 0) return amount;
        double taken = Math.Min(b.Hp, amount);
        b.Hp -= taken;
        if (b.Hp <= 0) Fry(b);
        return amount - taken;
    }

    /// <summary>A bubble gone and its generator broken with it, until it is repaired: shot to nothing, or its edge met another's.</summary>
    public void Fry(ShieldBubble b)
    {
        (b.Hp, b.Grown, b.Fried) = (0, 0, true);
        _s.Break(b.Cell);
    }

    void TickShield(double dt)
    {
        bool holds = Live && ShieldsOn; // (a short share only stops them building)
        foreach (ShieldBubble b in _bubbles)
        {
            if (holds && b.Recharging)
            {
                double gain = Math.Min(b.Block.Hp - b.Hp, b.Block.Recharge * Supply * dt);
                _foldOwed += gain * _rules.ShieldFoldPerHp;
                b.Hp += gain;
            }
            if (!holds) b.Hp = 0; // down: it builds up again from nothing
            b.Grown = b.Hp > 0 ? Math.Min(1, b.Grown + dt / _rules.ShieldGrowSeconds) : 0;
        }
        while (_foldOwed >= 1 && _storage.Remove(_rules.ShieldFuel, 1) > 0) _foldOwed -= 1;
    }

    /// <summary>
    /// The working generators' bubbles again when the build changes: one that still stands where it did, set as it was, keeps its bubble as
    /// it is. One set to another shape keeps its hit points and grows out again from its generator in its new shape (owner, 21 Dec: the
    /// shape is the generator's setting); every other bubble no longer there is gone (down, not burst).
    /// </summary>
    void RefreshShields(List<(Int3 Cell, Block Block, ShieldBlock Figures)> generators)
    {
        ShieldBubble[] old = _bubbles;
        _bubbles = new ShieldBubble[generators.Count];
        for (int i = 0; i < _bubbles.Length; i++)
        {
            var (cell, block, figures) = generators[i];
            Vector3 centre = _s.CentreOf(cell, block) * _s.Grid.CellSize;
            ShieldShape shape = _s.RecordAt(cell).Shield ?? ShieldShape.Sphere;
            ShieldBubble was = Array.Find(old, o => o.Cell == cell && o.Block == figures && o.Centre == centre);
            if (was != null && was.Shape == shape) _bubbles[i] = was;
            else _bubbles[i] = new ShieldBubble(cell, figures, centre, _rules.ShieldAcross, shape) { Hp = was?.Hp ?? 0 };
        }
        foreach (ShieldBubble o in old)
            if (Array.IndexOf(_bubbles, o) < 0 && !o.Fried) (o.Hp, o.Grown) = (0, 0);
    }

    /// <summary>Sets the shape of the bubble of the generator at an anchor cell; one up grows out again in it. False if it is no shield generator.</summary>
    public bool SetShape(Int3 cell, ShieldShape shape)
    {
        if (!_s.TryGet(cell, out Block b) || b.IsFiller || _s.TypeOf(b).Function != "shield") return false;
        _s.SetRecord(cell, _s.RecordAt(cell) with { Shield = shape });
        return true;
    }

    /// <summary>The shape the generator at an anchor cell is set to.</summary>
    public ShieldShape ShapeAt(Int3 cell) => _s.RecordAt(cell).Shield ?? ShieldShape.Sphere;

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
        (Spooling, SpoolLeft, _spoolOf, _jump) = (function, SpoolSeconds(function), SpoolSeconds(function), distance);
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
        return mw * SpoolSeconds(function);
    }

    /// <summary>Calls a spooling drive off: it winds down and nothing burns.</summary>
    public void Disengage() => Spooling = null;

    /// <summary>The spool's share done, 0 to 1 (0 with nothing spooling).</summary>
    public double SpoolShare => Spooling == null ? 0 : Math.Clamp(1 - SpoolLeft / _spoolOf, 0, 1);

    double _spoolOf; // (the whole of the spool going now, s)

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
