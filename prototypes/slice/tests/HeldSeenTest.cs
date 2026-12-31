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
/// - Stood against a wall, in a corner, at one or in a low passage, standing or crouched, nothing held goes into it, its grip stays in the fist, and the body is no deeper than with empty hands; an arrow and a bullet loosed there leave when, whence and whither they do in the open.
/// - The flash, the rounds and a tool's beam leave the muzzle drawn. Up on the tick the trigger is pressed, down a while after.
/// - On a ladder both hands are on the rungs; with the trigger pressed the gun is in the right hand, the left on the rung (a bow in the left, the right on the rung, unless there is room to draw it).
/// - Before an open door and in it what is raised points through it along the shot; under a low roof a drawn bow leans clear of it.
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
        // (Both stand here longer than anyone lives through some worlds' heat or cold.)
        foreach (Sleeper who in _game?.Sleepers.Where(s => s.Suit is { Dead: false }) ?? []) who.Suit.Vitals.Health = who.Suit.Sim.Data.Vitals.Health.Max;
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
        // (They stand here longer than anyone lives without it: the suit's air, and bottles in the pack that plug in by themselves.)
        b.Suit.Sim.Player.Gear.HelmetOn = true;
        b.Pack.Add("air-cell", 4);
        foreach (int x in _drive.Wait(30)) yield return x;
        foreach (int x in InTheFist(b)) yield return x;
        foreach (int x in AtAWall(b)) yield return x;
        foreach (int x in Follows(b)) yield return x;
        foreach (int x in Fires()) yield return x;
        foreach (int x in Works()) yield return x;
        foreach (int x in BeforeAnOpening(b)) yield return x;
        foreach (int x in UnderARoof(b)) yield return x;
        foreach (int x in OnALadder()) yield return x;
        _game.QueueFree();
        yield return 0;
    }

    CrouchRig _pad;

    /// <summary>A level pad with a bulkhead on it, on flat ground this far off, the one before it taken away: on some worlds the flat ground is the same, and its bulkhead stood right behind the next one's doors.</summary>
    CrouchRig Pad(float off)
    {
        _pad?.Clear();
        return _pad = CrouchRig.Build(_game, _play.FlatSpot(_game.Start, off, span: 10f));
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

    /// <summary>How far each thing's grip is from the fist that carries it in the plain hold, standing still with it low, m.</summary>
    readonly Dictionary<string, float> _plain = new();

    /// <summary>
    /// What is allowed, m: of the thing held in a wall, of the body in it past what it is with empty hands, and of the grip off the fist past the plain hold. In the open, at
    /// one wall and on a ladder; and where there is little room (<see cref="Tight"/>). COORDINATOR, 30 Dec: there each mend only moved a few centimetres somewhere else, in places
    /// one stands in for a second. What is held is kept the closest: it is what is seen to come out on the other side.
    /// </summary>
    static readonly (float Held, float Body, float Fist) Plain = (0.005f, 0.01f, 0.02f), Close = (0.02f, 0.06f, 0.06f);

    /// <summary>An inner corner, a low roof, a passage or its dead end.</summary>
    static bool Tight(string place) => place.Contains("inner corner") || place.Contains("passage");

    /// <summary>The furthest anything in the hands goes in a frame, walking or turning at an ordinary speed, m.</summary>
    const float Jump = 0.15f;

    /// <summary>How far the grip of what is drawn in a figure's hand is from the fist that carries it (a bow's the left, all else the right), m; far off with nothing drawn or that hand let go.</summary>
    float OffFist(Node3D figure, string item)
    {
        if (CharacterModel.HeldOf(figure) is not { } held) return 9f;
        HumanRig rig = CharacterModel.RigOf(figure);
        int by = rig.CarriedBy;
        if ((by == 0 ? rig.GripLeftOn : rig.GripRightOn) < 0.99f) return 9f;
        string drawing = GunModel.Rows.OfItem(item) is { } def ? (def.Base ?? def).Id : item;
        Transform3D into = held.Holder.GetParent<Node3D>().Transform * held.Holder.Transform;
        Vector3 grip = by == 1 && GunHands.Has(drawing) ? GunHands.HeldAt(drawing)[0].At : item == "scanner" ? new Vector3(0f, -0.055f, 0.016f) : into.AffineInverse() * rig.CarriedAt.Origin; // (a bow is had by its middle: the row has its string)
        return (into.AffineInverse() * rig.HoldOf(by)).DistanceTo(grip) * into.Basis.X.Length();
    }

    /// <summary>
    /// A bow drawn crouched under a low roof, 1.2 m and 1.5 m high and open all round: it is drawn, leant over as far as that takes, and neither it nor the body is in the roof
    /// further than anything may be where there is little room.
    /// </summary>
    IEnumerable<int> UnderARoof(Sleeper b)
    {
        GD.Print("-- a bow drawn under a low roof --");
        CrouchRig pad = Pad(80f);
        _game.Survivor.PlaceOutside((pad.Start + Vector3.Back * 3f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        float open = 0f, stood = 0f;
        foreach (float high in new[] { 0f, 1.5f, 1.2f })
        {
            Aabb roof = new(new Vector3(pad.Start.X - 1.6f, pad.Top + high, pad.Start.Z - 1.6f), new Vector3(3.2f, 0.4f, 3.2f));
            StaticBody3D slab = null;
            if (high > 0f)
            {
                slab = new StaticBody3D { CollisionLayer = GalHack.Physics.Layers.World, CollisionMask = 0, Position = roof.GetCenter() };
                slab.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = roof.Size } });
                _game.Zone.AddChild(slab);
            }
            float held = 0f, body = 0f, least = 9f, lean = 0f;
            string what = "";
            int seen = 0;
            b.Body.PlaceOutside((pad.Start with { Y = pad.Top + 0.05f }).ToNumerics());
            (b.Body.Yaw, b.Body.Pitch, b.Body.WantCrouch, b.Body.Legs.Move) = (0f, 0f, true, default);
            for (int i = 0; i < Settles + Sways * SwayTicks; i++)
            {
                if (i >= Settles && (i - Settles) % SwayTicks == 0) CharacterModel.SwayTo(_game.FigureOf(b), (i - Settles) / SwayTicks / (float)Sways);
                b.Holds = new HeldSight("hunting-bow", true, At: b.Body.WorldEye() + b.Body.WorldLook() * 20f);
                yield return 0;
                if (i < Settles || (i - Settles) % SwayTicks < SwayTicks - 2) continue;
                Node3D figure = _game.FigureOf(b);
                HumanRig rig = CharacterModel.RigOf(figure);
                least = MathF.Min(least, rig.HoldOf(0).DistanceTo(rig.HoldOf(1)));
                lean = MathF.Max(lean, Mathf.RadToDeg((figure.GlobalTransform * rig.CarriedAt).Basis.Y.AngleTo(Vector3.Up)));
                foreach (Node n in figure.FindChildren("*", nameof(MeshInstance3D), owned: false))
                {
                    if (n is not MeshInstance3D { Mesh: Mesh mesh } m || !m.IsVisibleInTree()) continue;
                    float deep = 0f;
                    for (int k = 0; k < mesh.GetSurfaceCount() && high > 0f; k++)
                        foreach (Vector3 v in mesh.SurfaceGetArrays(k)[(int)Mesh.ArrayType.Vertex].AsVector3Array()) deep = MathF.Max(deep, Deep(roof, m.GlobalTransform * v));
                    if (m.GetParent().Name != "Drawn") { seen++; held = MathF.Max(held, deep); }
                    else if (deep > body) (body, what) = (deep, PartOf(m.Name));
                }
            }
            slab?.QueueFree();
            yield return 0;
            if (high == 0f) { (open, stood) = (least, lean); continue; }
            Check(b.Body.Crouched && open > 0.5f && least > open - 0.05f, $"hunting-bow, crouched under a roof {high:F1} m high: drawn as in the open (the hands {least * 100f:F0} cm apart, {open * 100f:F0} in the open; it leans {lean:F0} degrees, {stood:F0} in the open)");
            Check(seen > 0 && held < Close.Held, $"hunting-bow, crouched under a roof {high:F1} m high: none of it in the roof ({held * 1000f:F0} mm at most; {Close.Held * 1000f:F0} allowed)");
            Check(body < Close.Body, $"hunting-bow, crouched under a roof {high:F1} m high: nor the body ({body * 1000f:F0} mm at most, {what}; {Close.Body * 1000f:F0} allowed)");
        }
        (b.Body.WantCrouch, b.Holds) = (false, default);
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
                            if (!low && !walks && !up) _plain[item] = MathF.Max(_plain.GetValueOrDefault(item), OffFist(figure, item));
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

    /// <summary>How deep a point is in a box, m: the way out by its nearest face (under 0: outside).</summary>
    static float Deep(Aabb box, Vector3 p)
    {
        Vector3 a = p - box.Position, b = box.End - p;
        return MathF.Min(MathF.Min(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y)), MathF.Min(a.Z, b.Z));
    }

    static string PartOf(string node) => node switch
    {
        "leg0u" or "leg1u" or "leg0l" or "leg1l" => "legs", "leg0f" or "leg1f" => "feet", "head" => "helmet", "body" => "trunk", _ => "arms and hands",
    };

    /// <summary>Ticks to come to rest in a place, the quarters of the sway looked at there, and the ticks for each.</summary>
    const int Settles = 50, Sways = 4, SwayTicks = 10;

    /// <summary>
    /// Stood with the body pushed against a wall, into an inner corner, at an outer one and through a low passage, standing and crouched, with nothing in hand and with
    /// each thing low and up. Nothing held is in the wall, and no part of the body goes deeper into it than with empty hands (told: how deep that is).
    /// </summary>
    IEnumerable<int> AtAWall(Sleeper b)
    {
        GD.Print("-- against a wall, in a corner, at one, in a low passage and at its dead end --");
        CrouchRig rig = Pad(60f);
        float mid = rig.Start.X, half = CrouchRig.Width / 2f, high = 3.4f;
        var side = new Aabb(new Vector3(mid + 3.9f, rig.Top, rig.Near - 0.5f), new Vector3(1f, high, 2.5f)); // (with the bulkhead, an inner corner)
        var wall = new StaticBody3D { CollisionLayer = GalHack.Physics.Layers.World, CollisionMask = 0, Position = side.GetCenter() };
        wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = side.Size } });
        _game.Zone.AddChild(wall);
        // The passage's dead end, and an inner corner under an ordinary ceiling.
        Aabb end = new(new Vector3(mid - half, rig.Top, rig.Far), new Vector3(CrouchRig.Width, high, CrouchRig.Length - 3.2f)), other = new(new Vector3(mid - 4.9f, rig.Top, rig.Near - 0.5f), new Vector3(1f, high, 2.5f)),
            ceiling = new(new Vector3(mid - 4.9f, rig.Top + 2.4f, rig.Near), new Vector3(3f, 0.3f, 2f));
        foreach (Aabb box in new[] { end, other, ceiling }) wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = box.Size }, Position = box.GetCenter() - side.GetCenter() });
        Aabb[] solid =
        {
            new(new Vector3(mid - half - 5f, rig.Top, rig.Far), new Vector3(5f, high, CrouchRig.Length)), new(new Vector3(mid + half, rig.Top, rig.Far), new Vector3(5f, high, CrouchRig.Length)),
            new(new Vector3(mid - half, rig.Top + CrouchRig.Gap, rig.Far), new Vector3(CrouchRig.Width, high - CrouchRig.Gap, CrouchRig.Length)), side, end, other, ceiling,
        };
        _game.Survivor.PlaceOutside((rig.Start + Vector3.Back * 2f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        var places = new (string Name, Vector3 At, float Yaw, bool Stands)[]
        {
            ("a flat wall", new(mid + 2.5f, 0f, rig.Near + 0.5f), 0f, true), ("a wall at their right", new(mid + 2.5f, 0f, rig.Near + 0.5f), MathF.PI / 2f, true), ("a wall at their left", new(mid + 2.5f, 0f, rig.Near + 0.5f), -MathF.PI / 2f, true),
            ("an outer corner", new(mid + half + 0.15f, 0f, rig.Near + 0.5f), 0f, true),
            ("an inner corner", new(mid + 3.9f - 0.5f, 0f, rig.Near + 0.5f), -MathF.PI / 4f, true), ("the side of a low passage", new(mid + half - 0.5f, 0f, rig.Near - 1.5f), -MathF.PI / 2f, false),
            ("a low passage", new(mid, 0f, rig.Near - 1.5f), 0f, false), ("a low passage's dead end", new(mid + half - 0.5f, 0f, rig.Near - 2.7f), -MathF.PI / 4f, false),
            ("an inner corner under a ceiling", new(mid - 3.9f + 0.5f, 0f, rig.Near + 0.5f), MathF.PI / 4f, true),
        };
        var points = new Dictionary<Mesh, Vector3[]>();
        var bare = new Dictionary<(string, bool), Dictionary<(string Part, int Sway), float>>();
        // The longest gun there is goes in with them.
        var lengths = new List<(float Length, string Of)>();
        foreach (WeaponDef def in _game.Arms.Table.All.Where(d => d.Item is { Length: > 0 }))
        {
            b.Holds = new HeldSight(def.Item);
            for (int i = 0; i < 4; i++) yield return 0;
            if (CharacterModel.HeldOf(_game.FigureOf(b)) is { } h && h.Gun?.Id == def.Id) lengths.Add((h.Long(null) + h.Behind(null), def.Item));
        }
        lengths.Sort((p, q) => q.Length.CompareTo(p.Length));
        GD.Print($"  the longest held: {string.Join(", ", lengths.Take(4).Select(l => $"{l.Of} {l.Length:F2} m"))} (of {lengths.Count})");
        foreach (string item in new[] { null, "line-rifle", "pump-scattergun", "tack-pistol", "hunting-bow", "sleeper-tool", "mining-drill", "scanner", lengths[0].Of }.Distinct())
        {
            // (By one wall, and where there is little room.)
            float[] held = new float[2], more = new float[2], loose = new float[2];
            string[] where = { "", "" }, what = { "", "" }, which = { "", "" };
            float far = 0f;
            int seen = 0;
            foreach (var (place, spot, yaw, stands) in places)
                foreach (bool low in stands ? new[] { false, true } : new[] { true })
                {
                    var empty = bare.TryGetValue((place, low), out var was) ? was : bare[(place, low)] = new();
                    int t = Tight(place) ? 1 : 0;
                    foreach (bool up in item == null ? new[] { false } : new[] { false, true })
                    {
                        b.Body.PlaceOutside(new Vector3(spot.X, rig.Top + 0.05f, spot.Z).ToNumerics());
                        (b.Body.Yaw, b.Body.Pitch, b.Body.WantCrouch) = (yaw, 0f, low);
                        // (Seen at the four quarters of the slow sway from foot to foot, each against empty hands at the same: it takes 25 mm.)
                        for (int i = 0; i < Settles + Sways * SwayTicks; i++)
                        {
                            int sway = (i - Settles + SwayTicks) / SwayTicks - 1;
                            if (sway >= 0 && (i - Settles) % SwayTicks == 0) CharacterModel.SwayTo(_game.FigureOf(b), sway / (float)Sways);
                            b.Body.Legs.Move = place switch { "a low passage" => default, "a wall at their right" => new(1f, 0f), "a wall at their left" => new(-1f, 0f), _ => new System.Numerics.Vector2(0f, -1f) };
                            b.Holds = item == null ? default : new HeldSight(item, up, At: b.Body.WorldEye() + b.Body.WorldLook() * 20f);
                            yield return 0;
                            if (sway < 0 || (i - Settles) % SwayTicks < SwayTicks - 2) continue;
                            if (b.Body.Crouched != low) { far = 9f; continue; }
                            if (place is "a flat wall" or "a wall at their right" or "a wall at their left") far = MathF.Max(far, b.Body.WorldFeet.Z - rig.Near);
                            if (item != null && OffFist(_game.FigureOf(b), item) is var off && off > loose[t]) (loose[t], which[t]) = (off, $"{place}, {(low ? "crouched" : "standing")}, {(up ? "up" : "low")}, {sway} quarters round the sway");
                            foreach (Node n in _game.FigureOf(b).FindChildren("*", nameof(MeshInstance3D), owned: false))
                            {
                                if (n is not MeshInstance3D { Mesh: Mesh mesh } m || !m.IsVisibleInTree()) continue;
                                if (!points.TryGetValue(mesh, out Vector3[] ps))
                                    points[mesh] = ps = Enumerable.Range(0, mesh.GetSurfaceCount()).SelectMany(k => mesh.SurfaceGetArrays(k)[(int)Mesh.ArrayType.Vertex].AsVector3Array()).Distinct().ToArray();
                                Transform3D at = m.GlobalTransform;
                                float deep = 0f;
                                foreach (Vector3 p in ps) { Vector3 q = at * p; foreach (Aabb box in solid) deep = MathF.Max(deep, Deep(box, q)); }
                                bool body = m.GetParent().Name == "Drawn";
                                string part = body ? PartOf(m.Name) : "held", here = $"{place}, {(low ? "crouched" : "standing")}, {(up ? "up" : "low")}";
                                if (!body) { seen++; if (deep > held[t]) (held[t], where[t]) = (deep, here); }
                                else if (item == null) empty[(part, sway)] = MathF.Max(empty.GetValueOrDefault((part, sway)), deep);
                                // (An archer's back beside a wall at their left is left as it is, the coordinator, 30 Dec: 3 cm at the far end of the sway, held to the wider limit.)
                                else if (deep - empty.GetValueOrDefault((part, sway)) is var past && (item == "hunting-bow" && up && !low && part == "trunk" && place == "a wall at their left" ? 1 : t) is var k && past > more[k]) (more[k], what[k]) = (deep - empty.GetValueOrDefault((part, sway)), $"{part}, {here}, {m.Name}, {sway} quarters round the sway");
                            }
                        }
                    }
                }
            if (item == null)
            {
                Check(far < 0.5f && bare.All(k => k.Key.Item2 || k.Value.All(v => v.Value < 0.005f)), $"standing with empty hands, nothing of the body is in a wall it is pushed against (its middle {far * 100f:F0} cm off it; {string.Join(", ", bare.Where(k => !k.Key.Item2).SelectMany(k => k.Value.Where(v => v.Value > 0.001f).Select(v => $"{v.Key} {v.Value * 1000f:F0} mm, {k.Key.Item1}")).DefaultIfEmpty("0 mm"))})");
                foreach (var k in bare.Where(k => k.Key.Item2)) GD.Print($"  (told, not checked: crouched at {k.Key.Item1} with empty hands, in the wall: {string.Join(", ", k.Value.GroupBy(v => v.Key.Part).Select(v => $"{v.Key} {v.Max(d => d.Value) * 1000f:F0} mm"))})");
                continue;
            }
            Check(seen > 0 && far < 0.5f, $"{item}: with it in hand the body right at the wall ({far * 100f:F0} cm from its middle at most)");
            for (int t = 0; t < 2; t++)
            {
                var most = t == 0 ? Plain : Close;
                string about = t == 0 ? "at one wall or an outer corner" : "in an inner corner, a low passage or its dead end";
                Check(held[t] < most.Held, $"{item}: none of it in a wall, a roof or a ceiling {about} ({held[t] * 1000f:F0} mm deep at most, {where[t]}; {most.Held * 1000f:F0} allowed)");
                Check(more[t] < most.Body, $"{item}: with it in hand no part of the body is deeper in the wall than with empty hands {about} ({more[t] * 1000f:F0} mm deeper at most, {what[t]}; {most.Body * 1000f:F0} allowed)");
                Check(loose[t] < _plain[item] + most.Fist, $"{item}: its grip in the fist {about} ({loose[t] * 1000f:F0} mm off at most, {which[t]}; {_plain[item] * 1000f:F0} in the plain hold, {most.Fist * 1000f:F0} more allowed)");
            }
        }
        foreach (string item in new[] { "line-rifle", "hunting-bow" }) foreach (int x in AlongACorner(b, rig, mid, solid, item)) yield return x;
        wall.QueueFree();
        (b.Body.WantCrouch, b.Body.Legs.Move, b.Holds) = (false, default, default);
        b.Body.PlaceOutside((rig.Start + new Vector3(-3f, 0f, 3f)).ToNumerics());
        foreach (int x in LoosedThere(rig, new Vector3(mid + 2.5f, rig.Top + 0.05f, rig.Near + 1f))) yield return x;
        foreach (int x in Flames(rig, new Vector3(mid + 2.5f, rig.Top + 0.05f, rig.Near + 1f))) yield return x;
    }

    /// <summary>
    /// Walked into an inner corner, turned out of it and along its other wall, then shuffled and turned about in it: what is held swings upright and back, never in the
    /// wall on the way, never quicker than a hand swings it, and not to and fro.
    /// </summary>
    IEnumerable<int> AlongACorner(Sleeper b, CrouchRig rig, float mid, Aabb[] solid, string item)
    {
        foreach (bool low in new[] { false, true })
            foreach (bool up in new[] { false, true })
            {
                float quickest = 0f, slid = 0f, deep = 0f, loose = 0f;
                int back = 0, frames = 0;
                string when = "";
                Vector3 way = default, grip = default, swung = default;
                b.Body.PlaceOutside(new Vector3(mid + 3.9f - 0.45f, rig.Top + 0.05f, rig.Near + 2.2f).ToNumerics());
                b.Body.WantCrouch = low;
                for (int i = 0; i < 420; i++)
                {
                    // (To the corner; turned left out of it in half a second and along the bulkhead; back; then about on the spot, and round.)
                    float turn = i < 110 ? 0f : i < 140 ? (i - 110) / 30f * MathF.PI / 2f : i < 200 ? MathF.PI / 2f : i < 220 ? MathF.PI / 2f - (i - 200) / 20f * MathF.PI * 0.75f : i < 320 ? -MathF.PI / 4f + 0.3f * MathF.Sin(i * 0.12f) : -MathF.PI / 4f + (i - 320) / 100f * MathF.Tau;
                    b.Body.Yaw = turn;
                    b.Body.Legs.Move = i < 110 ? new(0f, -1f) : i is >= 140 and < 180 ? new(0f, -0.5f) : i is >= 220 and < 270 ? new(0f, -1f) : i < 320 && i >= 270 ? new(MathF.Sin(i * 0.3f), -0.3f) : default;
                    b.Holds = new HeldSight(item, up, At: b.Body.WorldEye() + b.Body.WorldLook() * 20f);
                    yield return 0;
                    if (i < 40 || CharacterModel.HeldOf(_game.FigureOf(b)) is not { } h) { way = default; continue; }
                    loose = MathF.Max(loose, OffFist(_game.FigureOf(b), item));
                    Transform3D at = h.Holder.GlobalTransform;
                    foreach (Node n in h.Holder.FindChildren("*", nameof(MeshInstance3D), owned: false))
                        if (n is MeshInstance3D { Mesh: Mesh mesh } m && m.IsVisibleInTree())
                        {
                            Aabb box = mesh.GetAabb();
                            Vector3 a = m.GlobalTransform * (box.GetCenter() - box.Size * 0.5f * Vector3.Up), c = m.GlobalTransform * (box.GetCenter() + box.Size * 0.5f * Vector3.Up);
                            foreach (Aabb wall in solid) deep = MathF.Max(deep, MathF.Max(Deep(wall, a), Deep(wall, c)));
                        }
                    var frame = new Basis(Vector3.Up, b.Body.Yaw).Inverse();
                    Vector3 now = (frame * at.Basis.Y).Normalized(), held = frame * (at.Origin - _game.FigureOf(b).GlobalPosition);
                    if (way != default)
                    {
                        frames++;
                        float by = Mathf.RadToDeg(now.AngleTo(way));
                        Vector3 about = way.Cross(now);
                        if (by > quickest) (quickest, when) = (by, $"frame {i}");
                        slid = MathF.Max(slid, held.DistanceTo(grip));
                        if (by > 1.5f && swung.Dot(about) < 0f && swung.Length() > 0.026f) back++;
                        swung = about;
                    }
                    (way, grip) = (now, held);
                }
                string how = $"{(low ? "crouched" : "standing")}, {(up ? "up" : "low")}";
                Check(frames > 300 && quickest < 18f && slid < Jump && back <= 3,
                    $"{item} along a corner, {how}: it swings upright and back and never jumps ({quickest:F1} degrees a frame at most, {when}; {slid * 1000f:F0} mm; to and fro {back} times)");
                Check(deep < Close.Held, $"{item} along a corner, {how}: nor goes through the wall on the way ({deep * 1000f:F0} mm)");
                Check(loose < _plain[item] + Close.Fist, $"{item} along a corner, {how}: its grip in the fist all the way ({loose * 1000f:F0} mm off at most; {_plain[item] * 1000f:F0} in the plain hold)");
            }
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

    /// <summary>
    /// A flame leaves the nozzle drawn, and is on the sim's line where it ends: in the open and with the body against a wall, the thrower swung up before the face. There it
    /// goes no nearer the shooter's own head and trunk than it is wide (told: a rifle's round in the same place).
    /// </summary>
    IEnumerable<int> Flames(CrouchRig rig, Vector3 at)
    {
        Survivor me = _game.Survivor;
        _game.ThirdPerson = true;
        foreach (string item in new[] { "pressure-thrower", "line-rifle" })
        {
            foreach (int x in Take(item)) yield return x;
            WeaponDef def = _game.Arms.Table.OfItem(item);
            bool flame = def.Cone != null;
            _game.Pack.Add(def.Ammo, 8);
            foreach (int x in _drive.Tap(Key.R)) yield return x;
            for (int i = 0; i < 600 && !(_game.Local.Guns.InHand is { Loaded: > 0, Reloading: false }); i++) yield return 0;
            foreach (bool wall in new[] { false, true })
                foreach (bool low in new[] { false, true })
                {
                    me.PlaceOutside((wall ? at : new Vector3(at.X, at.Y, rig.Near + 2.2f)).ToNumerics());
                    (me.Yaw, me.Pitch) = (0f, 0f);
                    _game.Controls.Hold(Key.Ctrl, low);
                    foreach (int x in _drive.Wait(5)) yield return x;
                    _game.Controls.Hold(Key.W, wall);
                    foreach (int x in _drive.Wait(60)) yield return x;
                    _game.Controls.Hold(Key.W, false);
                    foreach (int x in _drive.Wait(120)) yield return x;
                    int from = 0, seen = 0;
                    float off = 0f, ends = 0f, near = 9f;
                    string by = "";
                    void Drawn(ulong who, Vector3 start, Vector3 muzzle)
                    {
                        if (who != _game.Local.Id) return;
                        from++;
                        off = MathF.Max(off, _game.SeenMuzzle(_game.Local) is Vector3 tip ? MathF.Max(tip.DistanceTo(muzzle), tip.DistanceTo(start)) : 9f);
                    }
                    var way = new Dictionary<int, (int Id, Vector3 Seen, Vector3 Sim)>();
                    _game.Arms.Fx.RoundDrawn += Drawn;
                    for (int i = 0; i < 60; i++)
                    {
                        _game.Controls.Primary = i < 40;
                        _game.Controls.PrimaryPressed = i == 0;
                        yield return 0;
                        Vector3[] body = null;
                        for (int s = 0; s < _game.Arms.Pool.Shots.Length; s++)
                        {
                            GalHack.Arms.Shot shot = _game.Arms.Pool.Shots[s];
                            if (!shot.Live || shot.Source != _game.Local.Id || shot.Visual != flame || shot.State != GalHack.Arms.ShotState.Flying) continue;
                            Vector3 now = _game.Arms.Fx.SeenAt(s), was = way.TryGetValue(s, out var w) && w.Id == shot.Id ? w.Seen : _game.SeenMuzzle(_game.Local) ?? now;
                            seen++;
                            way[s] = (shot.Id, now, shot.Pos.ToGodot());
                            body ??= HeadAndTrunk(_game.Figure);
                            if (was.DistanceTo(me.WorldEye()) > 1.5f) continue;
                            foreach (Vector3 p in body) if (Off(p, was, now) is var d && d < near) (near, by) = (d, $"{now.DistanceTo(was) * 100f:F0} cm of its way");
                        }
                    }
                    _game.Arms.Fx.RoundDrawn -= Drawn;
                    ends = way.Count == 0 ? 9f : way.Values.Max(w => w.Seen.DistanceTo(w.Sim));
                    string how = $"{item}, {(low ? "crouched" : "standing")}, {(wall ? "the body against a wall" : "a wall two metres off")}";
                    if (flame)
                    {
                        Check(from > 0 && seen > 0 && off < 0.02f, $"{how}: {from} licks of its flame drawn from the nozzle drawn ({off * 1000f:F0} mm off it at most)");
                        Check(ends < 0.12f, $"{how}: and each on the sim's line where it ends ({ends * 1000f:F0} mm off it at its last tick)");
                        Check(near > def.Tracer.Width / 2f, $"{how}: none goes through the shooter's own head or trunk ({near * 1000f:F0} mm from its middle at the nearest, {def.Tracer.Width * 500f:F0} its half width; {by})");
                    }
                    else GD.Print($"  (told, not checked: {how}: a round passes {near * 1000f:F0} mm from the shooter's own head or trunk at the nearest, {ends * 1000f:F0} mm off the sim's line at its last tick; {from} rounds)");
                }
            _game.Controls.ReleaseAll();
        }
        _game.ThirdPerson = false;
        me.PlaceOutside(rig.Start.ToNumerics());
        me.Yaw = MathF.PI;
        foreach (int x in _drive.Wait(30)) yield return x;
    }

    /// <summary>Every point of a figure's drawn head and trunk, in the world.</summary>
    static Vector3[] HeadAndTrunk(Node3D figure) =>
        figure.FindChildren("*", nameof(MeshInstance3D), owned: false).OfType<MeshInstance3D>().Where(m => m.IsVisibleInTree() && m.GetParent().Name == "Drawn" && PartOf(m.Name) is "helmet" or "trunk")
            .SelectMany(m => Enumerable.Range(0, m.Mesh.GetSurfaceCount()).SelectMany(k => m.Mesh.SurfaceGetArrays(k)[(int)Mesh.ArrayType.Vertex].AsVector3Array()).Distinct().Select(p => m.GlobalTransform * p)).ToArray();

    // ---- By its own record, and nothing drawn anew ------------------------------------------------------

    IEnumerable<int> Follows(Sleeper b)
    {
        foreach (int x in Take("line-rifle")) yield return x;
        if (b.Suit.Dead) throw new InvalidOperationException($"SET-UP MISS: the other sleeper is dead (lost since they came: {string.Join(", ", b.Suit.Lost.Select(l => $"{l.Key} {l.Value:F0}"))})");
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

    // ---- Before an opening ------------------------------------------------------------------------------

    /// <summary>How far what is raised may point off the way to where the shot goes, degrees.</summary>
    const float Points = 8f;

    /// <summary>The mining drill's, raised in a door 1 m wide, degrees (COORDINATOR, 31 Dec): carried the furthest out of all; to be looked at again with the 0.95 m drills.</summary>
    const float DrillInADoor = 20f;

    /// <summary>How far off the way to where they aim a thing raised is drawn to point, degrees.</summary>
    static float OffTheShot(Node3D figure, Vector3 aim)
    {
        if (CharacterModel.HeldOf(figure) == null) return 180f;
        Transform3D at = figure.GlobalTransform * CharacterModel.RigOf(figure).CarriedAt;
        return Mathf.RadToDeg(at.Basis.Y.AngleTo(aim - at.Origin));
    }

    /// <summary>STAGING: a wall of a base across the way they look with two doors in it, 1 m and 2 m wide, that open for a sleeper by themselves: the middle of each, its near face, and its solid blocks.</summary>
    internal static (Slice.Vessels.Vessel Wall, float[] Doors, float Near, Aabb[] Solid) Doorways(Slice.Surface.SurfaceZone zone, Vector3 foot)
    {
        var cat = zone.Data.Catalogue;
        var s = new GalHack.Structures.Structure(cat) { Name = "Doorways" };
        var middle = new List<float>();
        foreach (var (type, x) in new[] { ("door-plain-1x2x1", -2), ("door-plain-2x2x1", 2) })
        {
            var had = Enumerable.Range(-6, 13).Where(k => s.Has(new(k, 0, 0))).ToHashSet();
            s.Set(new GalHack.Structures.Int3(x, 0, 0), GalHack.Structures.Building.Make(s, cat.Type(type)));
            middle.Add((float)Enumerable.Range(-6, 13).Where(k => s.Has(new(k, 0, 0)) && !had.Contains(k)).Average());
        }
        var filled = new List<GalHack.Structures.Int3>();
        for (int x = -6; x <= 6; x++)
            for (int y = 0; y <= 2; y++)
                if (new GalHack.Structures.Int3(x, y, 0) is var c && !s.Has(c)) { s.Set(c, GalHack.Structures.Building.Make(s, cat.Type("steel"))); filled.Add(c); }
        s.Set(new GalHack.Structures.Int3(6, 0, -1), GalHack.Structures.Building.Make(s, cat.CoreType));
        s = TestRows.Ours(s);
        s.DirtyChunks.Clear();
        float cell = s.Grid.CellSize;
        var v = Slice.Vessels.Vessel.SpawnBase(zone, s, (foot + Vector3.Up * cell * 0.5f).ToNumerics(), 0f);
        Vector3 At(float x, float y, float z) => v.Body.InParentPoint(new System.Numerics.Vector3(x, y, z) * cell).ToGodot();
        return (v, middle.Select(x => At(x, 0f, 0f).X).ToArray(), At(0f, 0f, 0.5f).Z, filled.Select(c => new Aabb(At(c.X - 0.5f, c.Y - 0.5f, c.Z - 0.5f), Vector3.One * cell)).ToArray());
    }

    /// <summary>
    /// Stood right before an open door, in the middle of it and to either side, and in it, 1 m and 2 m wide: the way ahead is free, so what is raised points through it along the
    /// shot; and nothing held, nor the body, is in the wall to either side of it.
    /// </summary>
    IEnumerable<int> BeforeAnOpening(Sleeper b)
    {
        GD.Print("-- right before an opening --");
        CrouchRig pad = Pad(70f);
        var (wall, doors, near, solid) = Doorways(_game.Zone, pad.Start with { Y = pad.Top });
        Vector3 at = pad.Start with { Z = near + 0.5f };
        _game.Survivor.PlaceOutside((at + Vector3.Back * 6f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (string item in new[] { "line-rifle", "tack-pistol", "hunting-bow", "sleeper-tool", "mining-drill" })
        {
            float held = 0f, body = 0f, off = 0f, most = Points;
            string where = "", what = "", when = "";
            int seen = 0;
            bool open = true;
            foreach (var (door, aside, on) in new[] { (0, 0f, 0f), (0, 0.1f, 0f), (0, -0.1f, 0f), (0, 0f, 1f), (1, 0f, 0f), (1, 0.4f, 0f), (1, -0.4f, 0f), (1, 0f, 1f) })
                foreach (bool low in new[] { false, true })
                    foreach (bool up in new[] { false, true })
                    {
                        string here = $"{(on > 0f ? "in" : "before")} the door {door + 1} m wide{(aside == 0f ? "" : $", {MathF.Abs(aside) * 100f:F0} cm to the {(aside > 0f ? "right" : "left")}")}, {(low ? "crouched" : "standing")}, {(up ? "up" : "low")}";
                        b.Body.PlaceOutside(new Vector3(doors[door] + aside, pad.Top + 0.05f, at.Z - on).ToNumerics());
                        (b.Body.Yaw, b.Body.Pitch, b.Body.WantCrouch, b.Body.Legs.Move) = (0f, 0f, low, default);
                        Vector3 aim = default;
                        for (int i = 0; i < Settles; i++) { b.Holds = new HeldSight(item, up, At: aim = b.Body.WorldEye() + b.Body.WorldLook() * 20f); yield return 0; }
                        Node3D figure = _game.FigureOf(b);
                        open &= wall.Structure.Devices().Where(k => wall.Structure.TypeOf(k.Item2).IsDoor).MinBy(k => MathF.Abs(k.Item1.X - (door == 0 ? -2 : 2))).Item2.Open;
                        float may = item == "mining-drill" && door == 0 ? DrillInADoor : Points;
                        if (up && item != "hunting-bow" && OffTheShot(figure, aim) is var by && by / may > off / most) (off, when, most) = (by, here, may);
                        foreach (Node n in figure.FindChildren("*", nameof(MeshInstance3D), owned: false))
                        {
                            if (n is not MeshInstance3D { Mesh: Mesh mesh } m || !m.IsVisibleInTree()) continue;
                            float deep = 0f;
                            for (int k = 0; k < mesh.GetSurfaceCount(); k++)
                                foreach (Vector3 v in mesh.SurfaceGetArrays(k)[(int)Mesh.ArrayType.Vertex].AsVector3Array())
                                    foreach (Aabb box in solid) deep = MathF.Max(deep, Deep(box, m.GlobalTransform * v));
                            if (m.GetParent().Name == "Drawn") { if (deep > body) (body, what) = (deep, $"{PartOf(m.Name)}, {here}"); }
                            else { seen++; if (deep > held) (held, where) = (deep, here); }
                        }
                    }
            if (item != "hunting-bow") Check(off < most, $"{item} right before an opening: raised, it points along the shot through it ({off:F0} degrees off at most, {when}; {most:F0} allowed)");
            Check(open, $"{item} right before an opening: the doors are open for them");
            Check(seen > 0 && held < Plain.Held, $"{item} right before an opening: none of it in the wall beside it ({held * 1000f:F0} mm at most, {where})");
            Check(body < Plain.Body, $"{item} right before an opening: nor any of the body ({body * 1000f:F0} mm at most, {what})");
        }
        (b.Body.WantCrouch, b.Holds) = (false, default);
    }

    // ---- On a ladder ------------------------------------------------------------------------------------

    IEnumerable<int> OnALadder()
    {
        GD.Print("-- on a ladder, through the game's own keys --");
        _game.ThirdPerson = true;
        var cat = _game.Zone.Data.Catalogue;
        var built = new GalHack.Structures.Structure(cat) { Name = "Ladder" };
        for (int x = -1; x <= 1; x++)
            for (int y = 0; y <= 3; y++) built.Set(new GalHack.Structures.Int3(x, y, 1), GalHack.Structures.Building.Make(built, cat.Type("steel")));
        for (int y = 0; y <= 3; y++) built.Set(new GalHack.Structures.Int3(0, y, 0), GalHack.Structures.Building.Make(built, cat.Type("ladder"), null, GalHack.Structures.Orientations.Identity));
        built.Set(new GalHack.Structures.Int3(2, 0, 1), GalHack.Structures.Building.Make(built, cat.CoreType));
        built = TestRows.Ours(built);
        built.DirtyChunks.Clear();
        float cell = built.Grid.CellSize;
        Survivor me = _game.Survivor;
        CrouchRig pad = Pad(80f);
        me.PlaceOutside(pad.Start.ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        var v = Slice.Vessels.Vessel.SpawnBase(_game.Zone, built, (pad.Start + new Vector3(4f, cell * 0.5f, 0f)).ToNumerics(), 0f);
        foreach (int x in _drive.Wait(60)) yield return x;
        Vector3 foot = v.Body.InParentPoint(new System.Numerics.Vector3(0f, -0.4f, -0.4f) * cell).ToGodot(), into = v.Body.InParentPoint(new System.Numerics.Vector3(0f, -0.4f, 1f) * cell).ToGodot() - foot;
        // A wrist, in the figure's frame; and how far it is from where a hand holds a rung (its height goes with the climb).
        Vector3 Wrist(int i)
        {
            HumanRig rig = CharacterModel.RigOf(_game.Figure);
            return rig.Pose[rig.Layout.Pieces.FindIndex(p => p.Name == $"arm{i}l")] * new Vector3(0f, rig.Species.Figure.ForearmOf(i), 0f);
        }
        // Looking out from it, before any of it is shot away: the wall and the rail are beside them, and what is raised points along the shot.
        _game.Pack.Add(_game.Arms.Table.OfItem("hunting-bow").Ammo, 20);
        foreach (string item in new[] { "tack-pistol", "line-rifle", "hunting-bow" })
        {
            foreach (int x in Take(item)) yield return x;
            me.PlaceOutside((foot + Vector3.Up * 0.05f).ToNumerics());
            for (int i = 0; i < 90; i++)
            {
                _drive.Face(me.WorldEye() + into * 4f);
                _game.Controls.Hold(Key.W, me.WorldFeet.Y < foot.Y + 1.2f);
                yield return 0;
            }
            _game.Controls.ReleaseAll();
            Vector3 on = into.Normalized(), aside = on.Cross(Vector3.Up);
            foreach (var (name, look) in new[] { ("to the right", aside), ("to the left", -aside), ("behind them", -on) })
            {
                for (int i = 0; i < 45; i++) { _drive.Face(me.WorldEye() + look * 4f); _game.Controls.Primary = true; yield return 0; }
                if (item == "hunting-bow")
                {
                    // (Three pulls of the trigger, the button then held: each arrow leaves, and the string is drawn anew.)
                    int drawn = 0, had = 0, loosed = 0;
                    bool nocked = false;
                    float best = 180f, apart = 0f;
                    for (int i = 0; i < 300; i++)
                    {
                        _drive.Face(me.WorldEye() + look * 4f);
                        _game.Controls.Primary = true;
                        _game.Controls.PrimaryPressed = i % 100 == 0;
                        yield return 0;
                        if (!_game.Local.Holds.Empty) had++;
                        else if (nocked) loosed++;
                        nocked = !_game.Local.Holds.Empty;
                        HumanRig rig = CharacterModel.RigOf(_game.Figure);
                        if (!rig.Drawn || rig.GripLeftOn < 0.99f || rig.GripRightOn < 0.99f) continue;
                        drawn++;
                        apart = MathF.Max(apart, Wrist(0).DistanceTo(Wrist(1)));
                        Transform3D stands = _game.Figure.GlobalTransform;
                        best = MathF.Min(best, Mathf.RadToDeg((stands * rig.HoldOf(0) - stands * rig.HoldOf(1)).AngleTo(_game.Local.Holds.At - stands * rig.HoldOf(1))));
                    }
                    Check(me.Legs.Climb != GalHack.Physics.ClimbMode.None && loosed > 1 && drawn > 20 && best < 10f, $"{item}, on a ladder, looking {name}: drawn, both hands on it, along the shot ({drawn} ticks of the {had} with an arrow on it, {loosed} loosed, the hands {apart * 100f:F0} cm apart, {best:F0} degrees off)");
                    continue;
                }
                float off = OffTheShot(_game.Figure, _game.Local.Holds.At);
                Check(me.Legs.Climb != GalHack.Physics.ClimbMode.None && off < Points, $"{item}, on a ladder, looking {name}: it points along the shot ({off:F0} degrees off)");
            }
            _game.Controls.Primary = false;
            foreach (int x in _drive.Wait(150)) yield return x;
            if (item == "hunting-bow") Check(CharacterModel.HeldOf(_game.Figure) == null && MathF.Max(OffRung(0), OffRung(1)) < 0.05f, $"{item}, on a ladder: after the shot both hands are back on the rungs");
        }
        float OffRung(int i) => new Vector2(Wrist(i).X - (i == 0 ? -0.2f : 0.2f), Wrist(i).Z + 0.38f).Length() + MathF.Max(0f, MathF.Abs(Wrist(i).Y - 1.62f) - 0.17f);
        foreach (string item in new[] { "line-rifle", "tack-pistol", "hunting-bow" })
        {
            foreach (int x in Take(item)) yield return x;
            me.PlaceOutside((foot + Vector3.Up * 0.05f).ToNumerics());
            for (int i = 0; i < 90; i++)
            {
                _drive.Face(me.WorldEye() + into * 4f);
                _game.Controls.Hold(Key.W, me.WorldFeet.Y < foot.Y + 1.2f);
                yield return 0;
            }
            _game.Controls.ReleaseAll();
            foreach (int x in _drive.Wait(2)) yield return x;
            float both = MathF.Max(OffRung(0), OffRung(1));
            Check(me.Legs.Climb != GalHack.Physics.ClimbMode.None && CharacterModel.HeldOf(_game.Figure) == null && both < 0.05f, $"{item}, on a ladder: nothing in hand, both hands on the rungs ({both * 1000f:F0} mm off at most, {(me.Legs.Climb != GalHack.Physics.ClimbMode.None ? "climbing" : "NOT CLIMBING")})");
            for (int i = 0; i < 40; i++) { _game.Controls.Primary = true; yield return 0; }
            int by = item == "hunting-bow" ? 0 : 1;
            float carried = OffFist(_game.Figure, item), rung = OffRung(1 - by);
            _game.Controls.Primary = false;
            Check(me.Legs.Climb != GalHack.Physics.ClimbMode.None && carried < _plain[item] + Plain.Fist && rung < 0.05f, $"{item}, on a ladder with the trigger pressed: in the {(by == 0 ? "left" : "right")} hand (its grip {carried * 1000f:F0} mm off the fist; {_plain[item] * 1000f:F0} in the plain hold), the other on the rung ({rung * 1000f:F0} mm off)");
            foreach (int x in _drive.Wait(150)) yield return x;
        }
        _game.ThirdPerson = false;
    }

    // ---- A tool at work ---------------------------------------------------------------------------------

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
