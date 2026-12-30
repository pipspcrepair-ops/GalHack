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
/// - On a ladder both hands are on the rungs; with the trigger pressed the gun is in the right hand, the left on the rung (a bow in the left, the right on the rung).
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
        // (They stand here longer than anyone lives without it: the suit's air, and bottles in the pack that plug in by themselves.)
        b.Suit.Sim.Player.Gear.HelmetOn = true;
        b.Pack.Add("air-cell", 4);
        foreach (int x in _drive.Wait(30)) yield return x;
        foreach (int x in InTheFist(b)) yield return x;
        foreach (int x in AtAWall(b)) yield return x;
        foreach (int x in Follows(b)) yield return x;
        foreach (int x in Fires()) yield return x;
        foreach (int x in Works()) yield return x;
        foreach (int x in OnALadder()) yield return x;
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
        CrouchRig rig = CrouchRig.Build(_game, _play.FlatSpot(_game.Start, 60f, span: 10f));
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
        Check(!b.Suit.Dead, $"the other sleeper is alive ({b.Suit.Vitals.Health:F0} health; lost since they came: {string.Join(", ", b.Suit.Lost.Select(l => $"{l.Key} {l.Value:F0}").DefaultIfEmpty("nothing"))}; {_game.Suit.Sim.Data.Vitals.Health.Max:F0} is death)");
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
        CrouchRig pad = CrouchRig.Build(_game, _play.FlatSpot(_game.Start, 80f, span: 10f));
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
