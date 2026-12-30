using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Arms;
using GalHack.Physics.Engine;
using Godot;
using Slice.Arms;
using Slice.Game;
using Slice.Items;
using Slice.Player;
using WeatherKind = Weather.Model.WeatherKind;
using Wildlife;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// What a sleeper holds, as others see it (T7.34), on a fresh random world, through the game's own keys and, for another sleeper, by their record:
///
/// - Every weapon, tool and the scanner is in the figure's fist: standing, walking and crouched, held low and up; up, it points where it is aimed,
///   and the arms are their own length; nothing held goes under the ground they stand on, and a bow's string runs from tip to tip.
/// - Stood against a wall, standing or crouched, nothing held goes through it; an arrow and a bullet loosed there leave when, whence and whither they do in the open.
/// - The flash, the rounds and a tool's beam leave the muzzle drawn. Up on the tick the trigger is pressed, down a while after.
/// - A ladder, a chair: nothing in the hand; on a ladder with the trigger pressed it is in the right, the left on the rung.
/// - Another sleeper's figure goes by its own record, whatever the first one holds.
/// - A figure with nothing changed in its hand draws nothing anew.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/HeldSeenTest.tscn
/// </summary>
public partial class HeldSeenTest : Node
{
    const int WatchdogMinutes = 10;
    Game.Game _game;
    Driver _drive;
    Playthrough _play;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        Backstop.Limit(WatchdogMinutes);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (_game?.Suit != null) _game.Suit.Vitals.Health = _game.Suit.Sim.Data.Vitals.Health.Max;
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    /// <summary>Everything a hand can be seen to hold: the weapons that are items, the tools, the scanner, and the plain tool.</summary>
    IEnumerable<string> All => GunModel.Rows.All.Where(w => w.Item is { Length: > 0 } && w.Item != Weapons.Fists).Select(w => w.Item).Distinct()
        .Concat(PlayerInventory.ToolItems).Append(PlayerInventory.PlatingGun).Append(PlayerInventory.PaintGun).Append("scanner").Append("");

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        _play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Zone.Wildlife.Frozen = true;
        Vector3 spot = _play.FlatSpot(_game.Start, 40f, span: 12f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(spot.X, spot.Z) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.Wait(60)) yield return x;
        Sleeper b = null;
        foreach (int x in _drive.Harness.AddSleeper(_drive.Harness.Here(), _game.Survivor.WorldFeet + new Vector3(2.5f, 0f, -2f), s => b = s)) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;
        foreach (int x in InTheFist(b)) yield return x;
        foreach (int x in AtAWall(b)) yield return x;
        foreach (int x in Follows(b)) yield return x;
        foreach (int x in Fires()) yield return x;
        foreach (int x in Works()) yield return x;
        _game.QueueFree();
        yield return 0;
    }

    /// <summary>A slope faced uphill (its rise a metre: 20 degrees) and a step up, m, that what is held may dip into; told, not checked.</summary>
    const float Slope = 0.364f, StepUp = 0.25f;

    static float Off(Vector3 p, Vector3 a, Vector3 b) => p.DistanceTo(Geometry3D.GetClosestPointToSegment(p, a, b));

    /// <summary>Every point of what a figure holds, in its holder's frame.</summary>
    static Vector3[] PointsOf(HeldModel held)
    {
        var all = new HashSet<Vector3>();
        Transform3D root = held.Holder.GlobalTransform.AffineInverse();
        foreach (Node n in held.Holder.FindChildren("*", nameof(MeshInstance3D), owned: false))
            if (n is MeshInstance3D { Mesh: Mesh mesh } m && m.IsVisibleInTree())
                for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                    foreach (Vector3 v in mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].AsVector3Array()) all.Add(root * m.GlobalTransform * v);
        return all.ToArray();
    }

    // ---- In the fist ------------------------------------------------------------------------------------

    IEnumerable<int> InTheFist(Sleeper b)
    {
        GD.Print("-- everything a hand can hold, on another sleeper's figure, by their record --");
        Figure f = CharacterModel.Sleeper.Figure;
        Vector3 home = b.Body.WorldFeet;
        foreach (string item in All)
        {
            WeaponDef def = item == "" ? null : GunModel.Rows.OfItem(item);
            string drawing = def != null ? (def.Base ?? def).Id : item == "" ? PlayerInventory.SleeperTool : item;
            HoldKind kind = def != null ? Weapons.HoldOf(Weapons.PropOf(item)) : Weapons.HoldOf(item);
            float right = 0f, stood = 0f, left = 0f, astray = 0f, stretch = 0f;
            float under = 9f, slack = 0f, cant = 0f, uphill = 0f, step = 0f;
            string at = "", missing = "", lowest = "";
            Vector3[] points = null;
            foreach (bool low in new[] { false, true })
                foreach (bool walks in new[] { false, true })
                    foreach (bool up in new[] { false, true })
                    {
                        b.Body.PlaceOutside((home + Vector3.Up * 0.05f).ToNumerics()); // (the walks go nowhere near anything)
                        b.Body.WantCrouch = low;
                        string stance = $"{(low ? "crouched" : "standing")}{(walks ? ", walking" : "")}, {(up ? "up" : "low")}";
                        for (int i = 0; i < 40; i++)
                        {
                            b.Body.Legs.Move = walks ? new System.Numerics.Vector2(0f, -1f) : default;
                            Vector3 aim = b.Body.WorldEye() + b.Body.WorldLook() * 20f;
                            b.Holds = new HeldSight(item, up, At: aim);
                            yield return 0;
                            if (i < 25) continue;
                            Node3D figure = _game.FigureOf(b);
                            HeldModel held = CharacterModel.HeldOf(figure);
                            HumanRig rig = CharacterModel.RigOf(figure);
                            if (held == null) { missing = stance; continue; }
                            Transform3D into = held.Holder.GetParent<Node3D>().Transform * held.Holder.Transform;
                            Vector3 In(Vector3 p) => into.AffineInverse() * p;
                            float size = into.Basis.X.Length();
                            points ??= PointsOf(held);
                            Transform3D world = held.Holder.GlobalTransform;
                            float above = points.Min(p => (world * p).Y) - b.Body.WorldFeet.Y;
                            if (above < under) (under, lowest) = (above, stance);
                            foreach (Vector3 p in points)
                            {
                                Vector3 off = world * p - b.Body.WorldFeet;
                                float ahead = off.Dot(b.Body.WorldLook());
                                uphill = MathF.Max(uphill, ahead * Slope - off.Y);
                                if (ahead > Survivor.Radius) step = MathF.Max(step, StepUp - off.Y);
                            }
                            if (kind == HoldKind.Bow && up) cant = MathF.Max(cant, Mathf.RadToDeg(world.Basis.Y.AngleTo(Vector3.Up)));
                            if (kind == HoldKind.Bow)
                                foreach (string end in new[] { "string0", "string1" })
                                {
                                    Vector3 tip = figure.GlobalTransform * (CharacterModel.DrawnAt(figure, end)?.Origin ?? Vector3.One * 9f);
                                    slack = MathF.Max(slack, points.Min(p => (world * p).DistanceTo(tip)));
                                    float top = points.Max(p => MathF.Abs(p.Y)) * world.Basis.Y.Length(); // (a tip, not somewhere along the limb)
                                    slack = MathF.Max(slack, top - tip.DistanceTo(world.Origin));
                                }
                            if (kind != HoldKind.Bow && (GunHands.Has(drawing) || item == "scanner"))
                            {
                                Vector3 grip = GunHands.Has(drawing) ? GunHands.HeldAt(drawing)[0].At : new Vector3(0f, -0.055f, 0.016f);
                                float off = In(rig.HoldOf(1)).DistanceTo(grip) * size;
                                if (off > right) (right, at) = (off, stance);
                                if (!low) stood = MathF.Max(stood, off);
                            }
                            GunHold hold = kind == HoldKind.Hip ? GunHolds.AtHip(item) : GunHolds.Of(drawing);
                            if (hold.Two && kind is HoldKind.LongGun or HoldKind.Hip && rig.GripLeftOn > 0.999f)
                            {
                                float side = kind == HoldKind.Hip ? -hold.Wide : 0f;
                                Vector3 near = new Vector3(side, hold.Lift, -hold.Near) * GunMesher.Tenth, far = new Vector3(side, hold.Lift, -hold.Far) * GunMesher.Tenth;
                                left = MathF.Max(left, Off(In(rig.HoldOf(0)), near, far) * size);
                            }
                            if (up && kind is HoldKind.LongGun or HoldKind.Pistol or HoldKind.Tool or HoldKind.Hip)
                                astray = MathF.Max(astray, rig.AimError(figure.GlobalTransform.AffineInverse() * aim));
                            for (int arm = 0; arm < 2; arm++)
                            {
                                var (s, e, w) = rig.ArmOf(arm);
                                stretch = MathF.Max(stretch, MathF.Max(MathF.Abs(s.DistanceTo(e) - f.UpperArmOf(arm)), MathF.Abs(e.DistanceTo(w) - f.ForearmOf(arm))));
                            }
                        }
                    }
            string name = item == "" ? "the plain tool" : item;
            Check(missing == "", $"{name}: in the hand in every stance ({(missing == "" ? "none missing" : "missing " + missing)})");
            Check(right < 0.035f && right < stood + 0.005f && left < 0.03f, $"{name}: its grip in the fist, standing and crouched, still and walking, low and up (the right hand's middle {right * 1000f:F0} mm off it at most, {at}, {stood * 1000f:F0} standing; the left's {left * 1000f:F0} mm)");
            Check(stretch < 0.002f, $"{name}: both arms their own length ({stretch * 1000f:F1} mm off at most)");
            Check(points is { Length: > 8 } && under > 0f, $"{name}: nothing of it under the ground they stand on (its lowest point {under * 100f:F0} cm over their soles, {lowest}; {points?.Length ?? 0} points)");
            GD.Print($"  (told, not checked: facing up a slope of 20 degrees {name} would dip {uphill * 100f:F0} cm into it at most, and into a step of {StepUp * 100f:F0} cm right before them {step * 100f:F0} cm{(kind == HoldKind.Bow ? $"; drawn, the bow is canted {cant:F0} degrees at most" : "")})");
            if (kind == HoldKind.Bow) Check(slack < 0.05f, $"{name}: its string runs from tip to tip ({slack * 100f:F0} cm off at most)");
            Check(astray < 4f, $"{name}: up, it points where it is aimed ({astray:F1} degrees off at most)");
        }
        b.Body.WantCrouch = false;
        b.Body.Legs.Move = default;
        b.Holds = default;
        foreach (int x in _drive.Wait(60)) yield return x;
        Check(CharacterModel.HeldOf(_game.FigureOf(b)) == null, "nothing held, nothing drawn in the hand");
    }

    // ---- Against a wall ---------------------------------------------------------------------------------

    /// <summary>Stood with the body against a wall and facing it, the weapon low and up: how far the deepest point of it is in the wall.</summary>
    IEnumerable<int> AtAWall(Sleeper b)
    {
        GD.Print("-- against a wall --");
        CrouchRig rig = CrouchRig.Build(_game, _play.FlatSpot(_game.Start, 60f, span: 10f));
        Vector3 at = new(rig.Start.X + 3.5f, rig.Top + 0.05f, rig.Near + 1f);
        _game.Survivor.PlaceOutside((rig.Start + Vector3.Back * 2f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (string item in new[] { "line-rifle", "pump-scattergun", "tack-pistol", "hunting-bow", "sleeper-tool", "mining-drill", "scanner" })
        {
            float deepest = 0f, gap = 0f;
            string when = "";
            Vector3[] points = null;
            foreach (bool low in new[] { false, true })
                foreach (bool up in new[] { false, true })
                {
                    b.Body.PlaceOutside(at.ToNumerics());
                    (b.Body.Yaw, b.Body.Pitch, b.Body.WantCrouch) = (0f, 0f, low);
                    for (int i = 0; i < 70; i++)
                    {
                        b.Body.Legs.Move = i < 45 ? new System.Numerics.Vector2(0f, -1f) : default;
                        b.Holds = new HeldSight(item, up, At: b.Body.WorldEye() + b.Body.WorldLook() * 20f);
                        yield return 0;
                        if (i < 55 || CharacterModel.HeldOf(_game.FigureOf(b)) is not HeldModel held) continue;
                        points ??= PointsOf(held);
                        Transform3D world = held.Holder.GlobalTransform;
                        float deep = rig.Near - points.Min(p => (world * p).Z);
                        gap = MathF.Max(gap, b.Body.WorldFeet.Z - rig.Near);
                        if (deep > deepest) (deepest, when) = (deep, $"{(low ? "crouched" : "standing")}, {(up ? "up" : "low")}");
                    }
                }
            Check(points != null && gap < 0.6f && deepest < 0.03f, $"{item}: none of it in a wall they stand against ({deepest * 100f:F0} cm deep at most, {when}; their middle {gap * 100f:F0} cm from it)");
        }
        (b.Body.WantCrouch, b.Body.Legs.Move, b.Holds) = (false, default, default);
        b.Body.PlaceOutside((rig.Start + new Vector3(-3f, 0f, 3f)).ToNumerics());
        foreach (int x in LoosedThere(rig, at)) yield return x;
    }

    /// <summary>What is held is only drawn out of the wall's way: the shot there is the one in the open.</summary>
    IEnumerable<int> LoosedThere(CrouchRig rig, Vector3 at)
    {
        Survivor me = _game.Survivor;
        _game.ThirdPerson = true;
        foreach (string item in new[] { "hunting-bow", "line-rifle" })
        {
            foreach (int x in Take(item)) yield return x;
            WeaponDef def = _game.Arms.Table.OfItem(item);
            _game.Pack.Add(def.Ammo, 8);
            var shots = new List<(int Ticks, float Whence, float Whither, float Speed)>();
            foreach (bool wall in new[] { false, true })
            {
                me.PlaceOutside((wall ? at : rig.Start).ToNumerics());
                (me.Yaw, me.Pitch) = (wall ? 0f : MathF.PI, 0f);
                foreach (int x in _drive.Wait(5)) yield return x;
                _game.Controls.Hold(Key.W, wall);
                foreach (int x in _drive.Wait(45)) yield return x;
                _game.Controls.ReleaseAll();
                foreach (int x in _drive.Tap(Key.R)) yield return x;
                for (int i = 0; i < 600 && !(_game.Local.Guns.InHand is { Loaded: > 0, Reloading: false }); i++) yield return 0;
                foreach (int x in _drive.Wait(120)) yield return x;
                (int Ticks, float Whence, float Whither, float Speed)? shot = null;
                int ticks = 0;
                void Loosed(ulong by, Vector3 from, Vector3 muzzle)
                {
                    if (by != _game.Local.Id || shot != null) return;
                    GalHack.Arms.Shot s = _game.Arms.Pool.Shots.Where(q => q.Live && q.Source == by).MinBy(q => q.Age);
                    Vector3 whence = SleeperTool.MuzzleOf(me), to = _game.Arms.AimPoint(_game.Local) - whence, look = me.WorldLook();
                    Vector3 whither = to.Length() > 1.5f && to.Normalized().Dot(look) > 0.6f ? to : look; // (as ArmsHost.Fire has it, on main too)
                    shot = (ticks, whence.DistanceTo(s.Pos.ToGodot()), Mathf.RadToDeg(s.Vel.ToGodot().AngleTo(whither)), s.Vel.Length());
                }
                _game.Arms.Fx.RoundDrawn += Loosed;
                for (; ticks < 120 && shot == null; ticks++)
                {
                    _game.Controls.Primary = true;
                    _game.Controls.PrimaryPressed = ticks == 0;
                    yield return 0;
                }
                _game.Controls.Primary = false;
                _game.Arms.Fx.RoundDrawn -= Loosed;
                if (shot is { } seen) shots.Add(seen);
                if (wall) Check(me.WorldFeet.Z - rig.Near < 0.6f, $"{item}: fired with the body against the wall ({me.WorldFeet.Z - rig.Near:F2} m)");
            }
            string Said((int Ticks, float Whence, float Whither, float Speed) s) => $"{s.Ticks} ticks after the press, {s.Whence * 1000f:F0} mm from the sim's muzzle, {s.Whither:F1} degrees off the aim, {s.Speed:F0} m/s";
            Check(shots.Count == 2 && shots[0].Ticks == shots[1].Ticks && shots.All(s => s.Whence < 0.001f && s.Whither < 4f) && MathF.Abs(shots[0].Speed - shots[1].Speed) < 0.05f * shots[0].Speed,
                $"{item}: loosed against a wall as in the open ({string.Join("; at the wall ", shots.Select(Said))})");
        }
        _game.ThirdPerson = false;
        me.PlaceOutside(rig.Start.ToNumerics());
        me.Yaw = MathF.PI;
        foreach (int x in _drive.Wait(30)) yield return x;
    }

    // ---- By its own record, and nothing drawn anew ------------------------------------------------------

    IEnumerable<int> Follows(Sleeper b)
    {
        foreach (int x in Take("line-rifle")) yield return x;
        b.Holds = new HeldSight("tack-pistol");
        foreach (int x in _drive.Wait(5)) yield return x;
        HeldModel theirs = CharacterModel.HeldOf(_game.FigureOf(b)), ours = CharacterModel.HeldOf(_game.Figure);
        Check(theirs?.Gun?.Id == "tack-pistol" && ours?.Gun?.Id == "line-rifle", $"each figure holds what its own record says: theirs {theirs?.Gun?.Id ?? "nothing"}, ours {ours?.Gun?.Id ?? "nothing"}");
        int taken = CharacterModel.Taken;
        var meshes = theirs?.Holder.FindChildren("*", nameof(MeshInstance3D), owned: false).Select(n => ((MeshInstance3D)n).Mesh).ToList();
        foreach (int x in _drive.Wait(90)) yield return x;
        var after = CharacterModel.HeldOf(_game.FigureOf(b))?.Holder.FindChildren("*", nameof(MeshInstance3D), owned: false).Select(n => ((MeshInstance3D)n).Mesh).ToList();
        Check(CharacterModel.Taken == taken && meshes != null && after != null && meshes.SequenceEqual(after), $"with nothing changed in either hand, nothing is drawn anew in 90 frames ({CharacterModel.Taken - taken} times)");
        // The helmet goes on and off with the pistol in hand: the body is drawn anew, and holds it where it did.
        Vector3 At() => CharacterModel.HeldOf(_game.FigureOf(b)) is { } h && GodotObject.IsInstanceValid(h.Holder) && h.Holder.IsInsideTree() ? h.Holder.GlobalPosition : Vector3.Inf;
        bool helmet = b.Suit.Sim.Player.Gear.HelmetOn;
        Vector3 before = At();
        float moved = 0f;
        for (int k = 0; k < 2; k++)
        {
            b.Suit.Sim.Player.Gear.HelmetOn = k == 0 != helmet;
            for (int i = 0; i < 6; i++) { yield return 0; moved = MathF.Max(moved, At().DistanceTo(before)); }
        }
        Check(moved < 0.05f, $"the helmet on and off again with a pistol in hand, it is held as it was ({moved * 100f:F1} cm moved at most)");
        b.Holds = default;
    }

    IEnumerable<int> Take(string item)
    {
        if (_game.Pack[item] == 0) _game.Pack.Add(item, 1);
        foreach (int x in CoreScanStage.Hold(_play, item, _ => { })) yield return x;
        if (_game.Pack.HandItem != item) throw new InvalidOperationException($"SET-UP MISS: no {item} in hand");
        foreach (int x in _drive.Wait(10)) yield return x;
    }

    // ---- Shots leave the muzzle drawn -------------------------------------------------------------------

    IEnumerable<int> Fires()
    {
        GD.Print("-- fired in third person, through the game's own keys --");
        _game.ThirdPerson = true;
        _game.Survivor.Pitch = 0.1f;
        foreach (string item in new[] { "line-rifle", "tack-pistol", "pump-scattergun", "beam-rifle", "hunting-bow" })
        {
            foreach (int x in Take(item)) yield return x;
            WeaponDef def = _game.Arms.Table.OfItem(item);
            _game.Pack.Add(def.Ammo, 8);
            foreach (int x in _drive.Tap(Key.R)) yield return x;
            for (int i = 0; i < 600 && !(_game.Local.Guns.InHand is { Loaded: > 0, Reloading: false }); i++) yield return 0;
            foreach (int x in _drive.Wait(120)) yield return x; // (in hand a while: one that was loaded already is ready as well)
            int rounds = 0;
            float off = 0f;
            void Drawn(ulong by, Vector3 from, Vector3 muzzle)
            {
                if (by != _game.Local.Id) return;
                rounds++;
                off = MathF.Max(off, _game.SeenMuzzle(_game.Local) is Vector3 at ? MathF.Max(at.DistanceTo(muzzle), at.DistanceTo(from)) : 9f);
            }
            _game.Arms.Fx.RoundDrawn += Drawn;
            bool lowBefore = !_game.Local.Holds.Up;
            _game.Controls.Primary = _game.Controls.PrimaryPressed = true;
            yield return 0;
            bool upAt = _game.Local.Holds.Up;
            for (int i = 0; i < 90 && rounds == 0; i++) { _game.Controls.Primary = true; yield return 0; }
            _game.Controls.Primary = false;
            _game.Arms.Fx.RoundDrawn -= Drawn;
            Check(rounds > 0 && off < 0.02f, $"{item}: {rounds} rounds drawn from the muzzle drawn ({off * 1000f:F0} mm off it at most; {_game.Local.Guns.InHand?.Loaded} left in it)");
            int ticks = 0;
            while (_game.Local.Holds.Up && ticks < 300) { ticks++; yield return 0; }
            float stays = ticks / (float)Engine.PhysicsTicksPerSecond;
            Check(lowBefore && upAt && MathF.Abs(stays - HeldSight.StaysUp) < 0.1f, $"{item}: up on the tick the trigger is pressed ({upAt}), low before it ({lowBefore}), down {stays:F2} s after it is let go");
        }
    }

    /// <summary>The tools' beams start at the head drawn; back in first person the hands before the eye have them, as ever.</summary>
    IEnumerable<int> Works()
    {
        foreach (string item in PlayerInventory.ToolItems)
        {
            foreach (int x in Take(item)) yield return x;
            _game.Controls.Primary = true;
            foreach (int x in _drive.Wait(30)) { _game.Controls.Primary = true; yield return x; }
            Vector3? seen = CharacterModel.HeldOf(_game.Figure)?.Muzzle;
            float off = seen is Vector3 at ? at.DistanceTo(_game.Tool.Muzzle()) : 9f;
            _game.Controls.Primary = false;
            Check(off < 0.001f, $"{item}: in third person its beam starts at the head drawn ({off * 1000f:F0} mm off it)");
            yield return 0;
        }
        _game.ThirdPerson = false;
        foreach (int x in _drive.Wait(10)) yield return x;
        Check(_game.Hands.BarrelTip is Vector3 tip && tip.DistanceTo(_game.Tool.Muzzle()) < 0.001f, "and in first person at the head of the one before the eye");
    }
}
