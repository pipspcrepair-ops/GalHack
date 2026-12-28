using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using GalHack.Arms;
using GalHack.Physics.Engine;
using Godot;
using Slice.Surface;
using Wildlife;
using Layers = GalHack.Physics.Layers;

namespace Slice.Arms;

/// <summary>
/// The weapons of the wildlife sims' people and machines (a raider band, a squatter in a ruin, a
/// walking machine): each carries a real weapon item (<see cref="Weapons.ItemOf"/>, a machine its
/// <see cref="Species.Mount"/>), drawn as the player's own model in the hand or on the mount, fired
/// through <see cref="ArmsHost.FireFrom"/> from its muzzle with the row's own numbers, using up
/// rounds it carries, and dropped with what's left where it falls. One for each world (its <see cref="ArmsHost.People"/>): it is
/// the <see cref="Wildlife.Arming"/> every sim of that world carries, answering whether a gun reaches (rounds, range, a clear line
/// in that world), the shot (into that world), and a blow's damage (a hand weapon's, or bare hands').
/// </summary>
public sealed class SimArms
{
    readonly ArmsHost _host;
    readonly ConditionalWeakTable<Creature, Kit> _kits = new();
    readonly List<(Creature C, Kit K)> _firing = new();
    readonly List<Creature> _scan = new();
    float _drawIn;

    /// <summary>What one of them carries, and where its fire stands.</summary>
    public sealed class Kit
    {
        public Clip Clip;
        /// <summary>Rounds still to go in the burst under way, the time to the next, at whom.</summary>
        public int Pending;
        public float Next;
        public ITarget Target;
        /// <summary>The last look along the line to a target: when, and whether it was clear.</summary>
        public float LookedAt = -9f;
        public bool Clear;
        /// <summary>That line had someone in it (a friend, a bystander, you when it isn't at you): it steps for a clear one rather than fire.</summary>
        public bool Masked;
        /// <summary>The model drawn in its hand or on its mount, and the view it hangs on.</summary>
        public GunModel.Built Model;
        public Node3D On;
        public bool Mounted;
        public Rng Rng;
        /// <summary>How far the muzzle stands from the hand along the weapon's line, metres (the model's own, at the body's arm scale).</summary>
        public float Reach;
        /// <summary>How long the next round has waited for the weapon to come onto its mark, and how far off the mark the last round left, degrees.</summary>
        public float Held, LastOff;
    }

    /// <summary>Shots fired and blows struck by the sims' people and machines (tests).</summary>
    public int Shots, Drawn;
    /// <summary>Bursts not fired because the weapon never came onto its mark (tests).</summary>
    public int Dropped;
    /// <summary>The last round held for the aim: how far off it was, degrees (tests).</summary>
    public float LastHeldOff;

    public SimArms(ArmsHost host)
    {
        _host = host;
        Arming = new Arming(Reach, Fire, Blow, (c, t) => KitOf(c)?.Masked ?? false);
    }

    /// <summary>What its world's sims fight with (<see cref="WildSim.Arms"/>, given as each is made: <see cref="WildlifePatch.Rule"/>).</summary>
    public readonly Arming Arming;

    /// <summary>The world it arms: its creatures fire into it alone, along lines through its places.</summary>
    SurfaceZone Zone => _host.Zone;
    WildlifePatch Patch => Zone.Wildlife;
    /// <summary>The sims' fighting clock: physics ticks, never the wall clock (two runs of one seed look at the same moments).</summary>
    float _now;

    /// <summary>Its kit (made the first time it's asked): null for anything that fights with its body alone.</summary>
    public Kit KitOf(Creature c)
    {
        if (c == null) return null;
        if (_kits.TryGetValue(c, out Kit k)) return k;
        Species s = c.Species;
        if (!Arming.Carries(s)) return null;
        string item = s.Mechanical ? s.Mount : Weapons.ItemOf(s.Figure.Prop);
        WeaponDef def = _host.Table.OfItem(item);
        if (def == null) return null;
        var rng = Rng.For(s.Seed, "arms", c.Id);
        k = new Kit { Clip = Clip.Of(def, Zone.Data.Items, def.Delivery == Delivery.Strike ? 0 : rng.Between(1, 3)), Mounted = s.Mechanical, Rng = rng };
        k.Reach = def.Delivery == Delivery.Strike || s.Figure == null ? 0.1f : -GunLook.Build(def).Muzzle.Z * HumanBody.ArmScale(s.Figure);
        _kits.Add(c, k);
        return k;
    }

    /// <summary>A creature's middle in the zone, and the sim's origin.</summary>
    Vector3 WorldOf(Creature c, out Vector3 origin)
    {
        Patch.SimOf(c, out origin);
        return c.Position + origin;
    }

    float Reach(Creature c, ITarget t)
    {
        if (c.Dead) return 0f;
        Kit k = KitOf(c);
        if (k == null || k.Clip.Strike || k.Clip.Spent) return 0f;
        Vector3 at = WorldOf(c, out Vector3 origin);
        Vector3 aim = t.Position + origin + Vector3.Up * Arming.Chest(t);
        float range = k.Clip.Range;
        if ((aim - at).Length() > range) return 0f;
        // A clear line from where its gun is (looked at a few times a second, not every think).
        if (_now - k.LookedAt > 0.35f)
        {
            k.LookedAt = _now;
            Vector3 from = Muzzle(c, k, origin);
            k.Clear = Patch.Zone.Query.Clear(from, aim, Mask.ShotStop); // (what stops a shot: a trunk it took cover by, a crown's leaves)
            // And no body in it but its target's: it never fires through a friend (FireLine).
            k.Masked = k.Clear && FireLine.Masked(Patch, Zone.Places, from, aim, c, MeantOf(t));
            k.Clear &= !k.Masked;
        }
        return k.Clear ? range : 0f;
    }

    /// <summary>What a shot at a target is meant for, as a hit names it: the creature itself, a sleeper, a town's person (any sim's frame of them).</summary>
    static object MeantOf(ITarget t) => (t is FrameTarget f ? f.Inner : t) switch
    {
        CreatureTarget ct => ct.Creature,
        Slice.Player.SleeperTarget s => s.Sleeper,
        var who => who,
    };

    float Fire(WildSim w, Creature c, ITarget t)
    {
        Kit k = KitOf(c);
        if (k == null || k.Clip.Strike) return 0.5f;
        if (k.Clip.Loaded <= 0)
        {
            // Out: it reloads where it stands (the sound of it), or has nothing left.
            if (!k.Clip.Reload()) return 0.4f;
            c.Loosed = false;
            _host.Sounds.Play(k.Clip.Def, VoiceKind.Reload, WorldOf(c, out _));
            return k.Clip.Def.Reload;
        }
        k.Pending = Math.Min(k.Clip.Burst(k.Rng), k.Clip.Loaded);
        k.Next = 0f;
        k.Target = t;
        if (!_firing.Exists(f => f.C == c)) _firing.Add((c, k));
        // Its own cadence: the burst at the weapon's rate, then a breath before the next aim.
        return k.Pending * k.Clip.Def.SecondsPerShot + k.Rng.Range(0.35f, 0.9f) + (k.Clip.Def.Pump > 0f ? k.Clip.Def.Pump : 0f);
    }

    float Blow(Creature c)
    {
        Kit k = KitOf(c);
        if (k == null) return -1f;
        if (k.Clip.Strike) return k.Clip.Def.Damage;
        // A gun swung or butted when they're on you: a heavy blow, a machine's own strike.
        return k.Mounted ? -1f : _host.Table.Get(Weapons.Fists).Damage * 1.5f;
    }

    /// <summary>
    /// Where its shots leave, from the sim alone, drawn or not (ARCHITECTURE.md rule 12): out along the weapon's line from the
    /// hand as its sim rig holds it, as far as its muzzle stands; else its chest ahead of it, never at its feet. The flash is
    /// drawn at the model's own muzzle (<see cref="ArmsHost.FireFrom"/>).
    /// </summary>
    public Vector3 Muzzle(Creature c, Kit k, Vector3 origin)
    {
        if (c.Rig is HumanRig hr && hr.WeaponLine.LengthSquared() > 0.5f) return hr.WeaponGrip + hr.WeaponLine * k.Reach + origin;
        float h = c.Species.Figure?.Height ?? c.Species.BodyHeight;
        return c.Position + origin + Vector3.Up * h * 0.75f + c.Forward * 0.5f;
    }

    /// <summary>Every physics tick: bursts under way go round by round, and new bodies in view get their weapon drawn.</summary>
    public void Tick(float dt)
    {
        _now += dt;
        long fire = System.Diagnostics.Stopwatch.GetTimestamp();
        int shots = Shots;
        for (int i = _firing.Count - 1; i >= 0; i--)
        {
            var (c, k) = _firing[i];
            if (c.Dead || c.Removed || k.Pending <= 0 || k.Target == null || !k.Target.Attackable) { k.Pending = 0; _firing.RemoveAt(i); continue; }
            if ((k.Next -= dt) > 0f) continue;
            // Not until the weapon is on them: the round leaves along the barrel (or the arrow's line).
            Vector3 mark = k.Target.Position + Vector3.Up * Arming.Chest(k.Target);
            float off = c.Rig is HumanRig hr ? hr.AimError(mark) : 0f;
            if (off > HumanRig.OnMark)
            {
                // Still coming round: it waits; never on (turned away, on the move): the rest of the burst isn't fired.
                LastHeldOff = off;
                if ((k.Held += dt) >= HumanRig.AimWait) { k.Pending = 0; k.Held = 0f; Dropped++; }
                continue;
            }
            WorldOf(c, out Vector3 origin);
            Vector3 muzzle = Muzzle(c, k, origin);
            Vector3 aim = mark + origin;
            // Someone in the line by now (a friend, a bystander, you when it isn't at you): the round isn't fired, and the burst is over.
            if (FireLine.Masked(Patch, Zone.Places, muzzle, aim, c, MeantOf(k.Target))) { k.Pending = 0; k.Masked = true; FireLine.Held++; continue; }
            k.Held = 0f;
            k.LastOff = off;
            k.Next = k.Clip.Def.SecondsPerShot;
            if (!k.Clip.Shot()) { k.Pending = 0; continue; }
            c.Loosed = k.Clip.Loaded <= 0;
            k.Pending--;
            // A person's hands aren't a mount: a little less steady, and less again on the move.
            float unsteady = (k.Mounted ? 0.8f : 1.6f) + (c.Velocity.Length() > 0.8f ? 1.5f : 0f);
            _host.FireFrom(k.Clip.Def, muzzle, aim - muzzle, unsteady, c, model: k.Model, meant: MeantOf(k.Target));
            Shots++;
        }
        LastFireMs = (System.Diagnostics.Stopwatch.GetTimestamp() - fire) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        LastFired = Shots - shots;
        if ((_drawIn -= dt) > 0f) return;
        _drawIn = 0.5f;
        long t = System.Diagnostics.Stopwatch.GetTimestamp();
        DrawAll(Patch.Shown?.Sim, Patch.View, null);
        foreach (DeepSite site in Patch.Sites) DrawAll(site.Sim, null, site);
        LastDrawMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    }

    /// <summary>The last look for bodies to hang weapons on, main-thread ms (tests).</summary>
    public double LastDrawMs { get; private set; }

    /// <summary>The last tick's firing, main-thread ms, and the rounds fired in it (tests).</summary>
    public double LastFireMs { get; private set; }
    public int LastFired { get; private set; }

    /// <summary>Hangs each armed body's weapon model on its hand (or mount), once its view is built.</summary>
    void DrawAll(WildSim sim, WildlifeView patchView, DeepSite site)
    {
        if (sim == null || patchView == null && site == null) return;
        foreach (Creature c in sim.Creatures)
        {
            if (c.Dead || c.Removed || !Arming.Fights(c.Species)) continue;
            Kit k = KitOf(c);
            if (k == null || k.Clip.Def.Id == Weapons.Fists) continue;
            if (!k.Mounted && !Weapons.DrawnByGame(c.Species.Figure.Prop)) continue;
            CreatureView v = patchView != null ? patchView.ViewOf(c) : site.ViewOf(c);
            if (v == null) continue;
            Node3D on = k.Mounted ? v.Part(c.Species.Figure != null ? "arm1l" : "head") : v.Part("prop");
            if (on == null || on == k.On && k.Model != null && GodotObject.IsInstanceValid(k.Model.Root)) continue;
            if (on.GetNodeOrNull<Node3D>("Weapon") is Node3D old) { k.Model = GunModel.Of(old) ?? k.Model; k.On = on; continue; } // a view rebound to another of the same kind keeps its weapon
            float size = c.Species.Figure != null ? HumanBody.ArmScale(c.Species.Figure) : 1.2f;
            // In the hand or at the end of the forearm, the barrel along the limb; on a walker, under its head facing ahead.
            Transform3D at = k.Mounted && c.Species.Figure == null
                ? new Transform3D(Basis.Identity.Scaled(Vector3.One * size), new Vector3(0f, -c.Species.Body.HeadSize * 0.3f, -c.Species.Body.HeadSize * 0.4f))
                : k.Mounted ? new Transform3D(Clip.GunInProp.Scaled(Vector3.One * size), Vector3.Up * c.Species.Figure.Forearm) : Clip.InProp(k.Clip.Def, c.Species.Figure);
            k.Model = GunModel.Hang(on, k.Clip.Def, at);
            k.On = on;
            Drawn++;
        }
    }

    /// <summary>What a fallen one leaves of its weapon: the weapon item (a person's, not a machine's mount) and the ammo it had left.</summary>
    public void Drops(Creature c, GalHack.Items.Bill drops)
    {
        Kit k = KitOf(c);
        if (k == null) return;
        WeaponDef d = k.Clip.Def;
        var items = Zone.Data.Items;
        if (!k.Mounted && items.Has(d.Item)) drops.Add(d.Item, 1);
        if (k.Clip.ItemsLeft > 0 && items.Has(d.Ammo)) drops.Add(d.Ammo, k.Clip.ItemsLeft);
    }
}
