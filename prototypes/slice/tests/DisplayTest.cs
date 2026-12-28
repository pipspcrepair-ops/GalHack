using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using SurvivalVitals.Model;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The live displays (T7.40): every figure a display shows held beside the game's own value for it, on a fresh random world. The four kinds are in the gallery; a
/// thermometer has the game's own mild band and stays at its ends past them; a ring is full just where one breathes freely. Then a room on a base with a door and
/// an opening, its displays hung by the building rules: open, sealed by a force field and life support, its door open, a wall shot out and put back, its field
/// knocked down and grown back, its bank full, half and nearly empty, on its panels alone, out of fuel, switched off, a display shot. Then the harness's ship with
/// displays on it: standing, on its way up to orbit, and in space.
///
/// A display is told its figures a few times a second, so each is held against what the game's value was over the last quarter second.
///
/// Run: G:\GalHack\.tools\queue\test-q.ps1 -Project prototypes/slice -Scene res://tests/DisplayTest.tscn
/// </summary>
public partial class DisplayTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    /// <summary>What is held against what: a display's figure, and the game's value for it.</summary>
    readonly List<Watched> _watched = new();

    sealed record Watched(string Name, Func<float> Shows, Func<double> Is, double Within)
    {
        public readonly Queue<double> Was = new();
    }

    /// <summary>Ticks a display may be behind: it is told every quarter second, on a frame of its own.</summary>
    const int Behind = 22;

    public override void _Ready()
    {
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try
        {
            foreach (Watched w in _watched)
            {
                w.Was.Enqueue(w.Is());
                if (w.Was.Count > Behind) w.Was.Dequeue();
            }
            more = _run.MoveNext();
        }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        var play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        Kinds();
        string part = OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--part=")).Select(a => a["--part=".Length..]).FirstOrDefault();
        if (part is null or "room") foreach (int x in Room(play)) yield return x;
        if (part is null or "edits") foreach (int x in Edited(play)) yield return x;
        if (part is null or "diagram") foreach (int x in Diagrams(play)) yield return x;
        if (part is null or "ship") foreach (int x in Ship()) yield return x;
        if (part is "cost") foreach (int x in Cost(play)) yield return x;
        if (part is "diagram-cost") foreach (int x in DiagramCost(play)) yield return x;
    }

    // ---- what is held against what ---------------------------------------------------------------------

    static float Of(DeviceDraws.Showing d, DisplayFigure f) => d.Shown[(int)f];

    void Watch(string name, Func<DeviceDraws.Showing> display, DisplayFigure f, Func<double> game, double within = 0.004) =>
        _watched.Add(new Watched($"{name} {f}", () => display() is { } d ? Of(d, f) : float.NaN, game, within));

    /// <summary>Which displays are off what the game says, over the ticks one may be behind.</summary>
    List<string> Off() => _watched.Where(w => w.Shows() is var s && !(s >= w.Was.Min() - w.Within && s <= w.Was.Max() + w.Within))
        .Select(w => $"{w.Name} shows {w.Shows():F3}, the game's {w.Was.Min():F3} to {w.Was.Max():F3}").ToList();

    string Now(params string[] names) => string.Join(", ", _watched.Where(w => names.Any(w.Name.StartsWith)).Select(w => $"{w.Name} {w.Shows():F3}"));

    /// <summary>What a check rests on: not one itself.</summary>
    static void Set(bool up, string miss) { if (!up) throw new InvalidOperationException($"SET-UP MISS: {miss}"); }

    void Agree(string when, string shown)
    {
        List<string> off = Off();
        Check(off.Count == 0, $"{when}, every display shows the game's own values: {(off.Count == 0 ? shown : string.Join("; ", off))}");
    }

    // The scales as they were drawn and agreed: -130 to 170 °C, breath by the game's one rule.
    static double Warm(double c) => Math.Clamp((c + 130) / 300, 0, 1);
    static double Breath(double c, double oxygen, bool toxic) => 1 - GameData.Shared.Breathing.Oxygen.Shortness(oxygen, toxic, GameData.Shared.Breathing.Temperature.HardToBreathe(c));

    Exposure Outside(Vessel v, Vector3 at)
    {
        Vector3 p = v.ToWorld(at.ToNumerics());
        return v.Zone.Outside(new Pos(p.X, p.Y, p.Z), _game.Clock, out _);
    }

    // ---- the kinds -------------------------------------------------------------------------------------

    void Kinds()
    {
        GD.Print("-- the kinds --");
        Catalogue cat = _game.Zone.Data.Catalogue;
        string[] kinds = { "flight", "air", "power", "bay", "ship" };
        var offered = _game.Builder.DecoChoices().Select(c => c.Id).ToHashSet();
        Check(kinds.All(k => offered.Contains("block:display-" + k)), $"each kind of display is a piece of its own in the gallery from the start: {string.Join(", ", kinds.Where(k => !offered.Contains("block:display-" + k)).DefaultIfEmpty("all five"))}");
        var live = cat.Types.Skip(1).SelectMany(t => t.Styles ?? new[] { t }).SelectMany(t => (t.Forms ?? new[] { t }).Take(1)).SelectMany(t => t.Parts.Concat(t.Detail).Where(p => p.Finish?.Live != null).Select(p => (t, p.Finish.Live.Shows.Name)))
            .Select(x => $"{x.t.Id}/{x.t.StyleId} {x.Name}").Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        Check(live.SequenceEqual(new[] { "display-air/a air", "display-bay/a bay", "display-flight/a flight", "display-power/a power", "display-ship/a ship", "screen/b air", "shelf/c air", "shelf/e craft" }),
            $"the five pieces, the ship's two boards and its tall screen show their figures, and no other look does: {string.Join(", ", live)}");
        var comfort = GameData.Shared.Breathing.Temperature.AmbientComfort;
        Check(Math.Abs(Warm(comfort.Low) - Display.WarmFrom) < 0.001 && Math.Abs(Warm(comfort.High) - Display.WarmTo) < 0.001,
            $"a thermometer's green band is what a sleeper stands bare, {comfort.Low} to {comfort.High} °C ({Display.WarmFrom} to {Display.WarmTo} of it)");
        double[] past = { -400, -131, -130, -65, 20, 120, 170, 171, 900 };
        Check(past.All(c => Math.Abs(Display.Warm(c) - Warm(c)) < 1e-5) && Display.Warm(-400) == 0 && Display.Warm(-131) == 0 && Display.Warm(900) == 1 && Display.Warm(171) == 1 && Display.Warm(120) < 1,
            $"past either end of its scale a thermometer stays at that end: {string.Join(", ", past.Select(c => $"{c} °C {Display.Warm(c):F2}"))}");
        // A bar at nothing lights nothing, and at its most lights all of it; what comes and goes with a figure is gone while it has none.
        var wrong = new List<string>();
        foreach (Display d in Display.All)
            foreach (LivePart p in d.Parts.Where(p => p.Fills != null))
            {
                if (p.Share.Any(s => s < 0) && p.Fills is not (DisplayFigure.Speed or DisplayFigure.Height)) wrong.Add($"{d.Name}: a {p.Fills} part is lit at nothing");
                if (p.Share.Min() >= 1) wrong.Add($"{d.Name}: a {p.Fills} part is never lit");
            }
        Check(wrong.Count == 0, $"at nothing no bar is lit, and at its most each is: {string.Join("; ", wrong.Distinct().Take(6).DefaultIfEmpty("all"))}");
    }

    /// <summary>A structure saved and loaded again has its cupboard as it stood: its style, the way it faces, and the ship on its glass.</summary>
    static void Kept(Structure s, string file)
    {
        static (Int3 At, int Rot, string Shows)[] Cupboards(Structure of) => of.Blocks().Where(b => of.LookOf(b.block) is { Id: "shelf", StyleId: "e" })
            .Select(b => (b.pos, (int)b.block.Rot, of.LookOf(b.block).Parts.Concat(of.LookOf(b.block).Detail).Select(p => p.Finish?.Live?.Shows.Name).FirstOrDefault(n => n != null))).ToArray();
        var stood = Cupboards(s);
        var loaded = Cupboards(GalHack.Structures.Blueprint.Load(GalHack.Structures.Blueprint.Save(s), s.Catalogue, out _));
        Check(stood.Length == 1 && loaded.SequenceEqual(stood) && loaded[0].Shows == "craft", $"a blueprint keeps the cupboard with the ship on it ({file}: {string.Join(", ", stood)}; loaded {string.Join(", ", loaded)})");
    }

    // ---- a room on a base ------------------------------------------------------------------------------

    /// <summary>The rooms this test hangs displays in, as it stands them (BacksTest looks at them without the game).</summary>
    internal static IEnumerable<Structure> RoomsOf(Catalogue cat)
    {
        Structure room = FieldRig.PlanOf(cat), edited = FieldRig.PlanOf(cat), roofed = FieldRig.PlanOf(cat);
        Furnish(room);
        room.Name = "room";
        HangPower(edited);
        edited.Name = "edited base";
        HangShips(roofed, Roof(roofed));
        roofed.Name = "room on a roof";
        return new[] { room, edited, roofed };
    }

    /// <summary>The field rig's room with every kind in it, one outside, the ship's board, and a panel on its roof: each one's anchor.</summary>
    static Dictionary<string, Int3> Furnish(Structure s)
    {
        var refused = new List<string>();
        Dictionary<string, Int3> hung = new();
        void Hang(string name, string id, Int3 low, Dir front, int style = 0)
        {
            var (at, b) = LivingTest.At(s, s.Catalogue.Type(id), low, LivingTest.Facing(front), style);
            if (Building.Place(s, at, b, GalHack.Claims.Claim.Sleepers) is var e and not PlaceError.None) refused.Add($"{name}: {e}");
            hung[name] = at;
        }
        Hang("air", "display-air", new Int3(1, 2, 1), Dir.PosX);
        Hang("bay", "display-bay", new Int3(1, 2, 2), Dir.PosX);
        Hang("power", "display-power", new Int3(1, 1, 2), Dir.PosX);
        Hang("flight", "display-flight", new Int3(3, 3, 4), Dir.NegZ);
        Hang("board", "shelf", new Int3(1, 1, 3), Dir.PosX, style: 2);
        Hang("outer", "display-air", new Int3(8, 3, 4), Dir.PosX);
        Hang("sun", "solar-t1", new Int3(3, 6, 2), Dir.NegZ);
        Set(refused.Count == 0, $"a display can't hang there: {string.Join("; ", refused)}");
        return hung;
    }

    IEnumerable<int> Room(Playthrough play)
    {
        GD.Print("-- a room on a base --");
        FieldRig rig = FieldRig.Build(_game, play.FlatSpot(_game.Start, 30f, span: 12f));
        Vessel v = rig.Room;
        Structure s = v.Structure;
        Dictionary<string, Int3> hung = Furnish(s);
        v.ApplyEdits();
        _game.Survivor.PlaceAboard(v, rig.Local(4f, 0.55f, 1.6f));
        Harness.TimeOfDay(_game.Zone, Harness.SunHour(_game.Zone, true));
        foreach (int x in _drive.Wait(30)) yield return x;

        DeviceDraws.Showing On(string name) => v.View.Displays.Where(d => d.Anchor == hung[name]).Select(d => d.Display).FirstOrDefault();
        // Where the sleeper stands is the room the inner ones hang in: its air is what their suit has round it, read there and not from the room.
        Suit suit = _game.Suit;
        foreach (string name in new[] { "air", "board", "bay" })
        {
            Vector3 middle = On(name)?.Pane.Middle ?? Vector3.Zero;
            if (name != "bay") Watch(name, () => On(name), DisplayFigure.RoomWarm, () => Warm(suit.Air?.Temperature ?? Outside(v, middle).Temperature));
            Watch(name, () => On(name), DisplayFigure.RoomAir, () => suit.Air is { } a ? Breath(a.Temperature, a.Oxygen, a.Toxic) : Breath(Outside(v, middle).Temperature, Outside(v, middle).OxygenPercent, Outside(v, middle).Toxic));
        }
        foreach (string name in new[] { "air", "board", "outer" })
        {
            Vector3 middle = On(name)?.Pane.Middle ?? Vector3.Zero;
            Watch(name, () => On(name), DisplayFigure.OutWarm, () => Warm(Outside(v, middle).Temperature));
            Watch(name, () => On(name), DisplayFigure.OutAir, () => Outside(v, middle) is var e ? Breath(e.Temperature, e.OxygenPercent, e.Toxic) : 0);
        }
        Vector3 out_ = On("outer")?.Pane.Middle ?? Vector3.Zero;
        Watch("outer", () => On("outer"), DisplayFigure.RoomWarm, () => Warm(Outside(v, out_).Temperature));
        StructurePower p = v.Power;
        double Scale() => (p.GeneratorMW + p.SolarMW) / 0.8;
        ForceField f = null;
        Watch("bay", () => On("bay"), DisplayFigure.Field, () => f is { Holding: true } ? 1 : 0);
        Watch("power", () => On("power"), DisplayFigure.Charge, () => p.ChargeMJ / p.CapacityMJ, 0.006);
        Watch("power", () => On("power"), DisplayFigure.Low, () => p.Low ? 1 : 0);
        Watch("power", () => On("power"), DisplayFigure.Made, () => Math.Min(1, p.OutputMW / Scale()));
        Watch("power", () => On("power"), DisplayFigure.Used, () => Math.Min(1, p.DrawMW / Scale()));
        Watch("flight", () => On("flight"), DisplayFigure.Speed, () => -1);
        Watch("flight", () => On("flight"), DisplayFigure.Drift, () => -1);
        Watch("flight", () => On("flight"), DisplayFigure.Fuel, () => p.FuelUnits <= 0 ? 0 : Math.Clamp(p.SecondsLeft / 3600, 0, 1));

        foreach (int x in _drive.Wait(60)) yield return x;
        int built = v.View.Rebuilt;
        Set(On("air") != null && suit.Air == null && !rig.Sealed(), "the room isn't open to the world through its opening");
        Agree("standing, the room open to the world", Now("air", "bay"));

        f = new ForceField(FieldRig.OpeningMin, FieldRig.OpeningMax, 2, "force-field-t1");
        for (int i = 0; i < 4; i++) Building.Place(s, f.Corner(i), Building.Make(s, ForceFields.Emitter(s.Catalogue), null, f.CornerRot(i)), GalHack.Claims.Claim.Sleepers);
        f.Strength = _game.Zone.Data.Rules.ForceFields.TierOf(f.Tier).Strength;
        s.Fields.Add(f);
        v.ApplyEdits();
        foreach (int x in _drive.Wait(240)) yield return x;
        built = v.View.Rebuilt;
        Set(rig.Sealed() && suit.Air != null, "its force field up, the room isn't sealed");
        Check(Of(On("bay"), DisplayFigure.Field) == 1, $"its force field up, the bay's display shows it up ({Now("bay")})");
        Agree("sealed, its life support filling it", Now("air", "bay", "board"));
        for (int i = 0; i < 3600 && Of(On("air"), DisplayFigure.RoomAir) < 1; i++) yield return 0;
        Check(Of(On("air"), DisplayFigure.RoomAir) == 1 && GameData.Shared.Breathing.Oxygen.FreelyBreathable(suit.Air.Oxygen, suit.Air.Toxic, GameData.Shared.Breathing.Temperature.HardToBreathe(suit.Air.Temperature)),
            $"its ring is full once one breathes freely in it ({suit.Air?.Oxygen:F1} %, {suit.Air?.Temperature:F1} °C)");

        // Its door, held open as if someone stood in it: its own field holds the air while the room has power.
        var was = _game.Doors.Feet;
        Vector3 inDoor = rig.World(FieldRig.Door.X, FieldRig.Door.Y, FieldRig.Door.Z) - Vector3.Up * 0.9f;
        _game.Doors.Feet = () => new[] { inDoor };
        _game.Doors.Use(v, FieldRig.Door);
        foreach (int x in _drive.Wait(90)) yield return x;
        Set(BlockDoors.IsOpen(v, FieldRig.Door), "its door didn't open");
        Agree("with its door open", Now("air"));
        _game.Doors.Feet = was;

        // The bank, and what is drawn from it.
        foreach (double share in new[] { 0.62, 0.03, 0.9 })
        {
            p.ChargeMJ = p.CapacityMJ * share;
            foreach (int x in _drive.Wait(30)) yield return x;
            Agree($"with its bank at {share:P0}", Now("power", "flight"));
        }
        Check(v.View.Rebuilt == built, $"and not a chunk was drawn again for any of it ({v.View.Rebuilt - built})");
        var told = v.View.DisplayWork;
        float[] one = On("power").Shown, same = one.ToArray();
        Check(DisplayArt.Show(On("power").Node, same, one) == 0 && told.Read > 0 && told.Told < told.Read * 3, $"a figure is handed over only when it changes ({told.Told} values in {told.Read} readings)");

        // Out of fuel, and then on its panels alone.
        foreach (var (id, n) in v.Storage.Contents.ToList()) v.Storage.TryTake(Bill.Of((id, n)));
        p.ChargeMJ = p.CapacityMJ * 0.5;
        foreach (int x in _drive.Wait(900)) yield return x;
        Agree("out of fuel", Now("power", "flight"));
        Check(Of(On("flight"), DisplayFigure.Fuel) is 0 || p.FuelUnits > 0, $"its fuel gone, the clock shows none left ({p.FuelUnits:F1} units, {Of(On("flight"), DisplayFigure.Fuel):F2})");
        double sun = p.SolarNowMW;
        Set(sun > 0, "no sun on the panels at the highest it stands here");
        Check(p.OutputMW > 0 && Of(On("power"), DisplayFigure.Made) > 0, $"what its panels make shows as power made ({sun:F2} MW of sun, {p.OutputMW:F2} MW taken: {Now("power Made")})");
        v.Storage.Add("biofuel", 40);

        // A wall shot out, and put back.
        Int3 wall = new(0, 3, 3);
        Block whole = s.Get(wall);
        for (int i = 0; i < 40 && s.TryGet(wall, out _); i++)
        {
            v.Hits.Shot(wall, v.ToWorld(StructureBridge.CellCenter(s, wall)).ToNumerics(), N.Vector3.UnitX, 5000f, DamageType.Kinetic);
            yield return 0;
        }
        foreach (int x in _drive.Wait(60)) yield return x;
        Set(!s.TryGet(wall, out _) && suit.Air == null, "a wall shot out, the room isn't the world's");
        Agree("with the room holed", Now("air"));
        Check(Math.Abs(Of(On("air"), DisplayFigure.RoomWarm) - Of(On("air"), DisplayFigure.OutWarm)) < 1e-4, $"its display reads the same inside as out ({Now("air")})");
        s.Set(wall, Building.Make(s, s.Catalogue.Type("iron-plated")));
        v.ApplyEdits();
        foreach (int x in _drive.Wait(90)) yield return x;
        Set(suit.Air != null, "the wall put back, it isn't a room again");
        Agree("with the wall put back", Now("air"));

        // Its field knocked down, and grown back.
        ForceFields.Hit(v, f, f.Strength + 100f);
        foreach (int x in _drive.Wait(90)) yield return x;
        Set(!f.Holding, "its field, knocked down, holds");
        Check(Of(On("bay"), DisplayFigure.Field) == 0, $"its field knocked down, the bay's display shows it down ({Now("bay")})");
        Agree("with its field down, the bay open to the outside", Now("air", "bay"));
        _game.Fields.TimeScale = 20f;
        for (int i = 0; i < 1200 && !f.Holding; i++) yield return 0;
        foreach (int x in _drive.Wait(60)) yield return x;
        _game.Fields.TimeScale = 1f;
        for (int i = 0; i < 3600 && Of(On("bay"), DisplayFigure.RoomAir) < 1; i++) yield return 0;
        Check(Of(On("bay"), DisplayFigure.Field) == 1, $"its field grown back, the bay's display shows it up again ({Now("bay")})");
        Agree("with its field grown back", Now("air", "bay"));

        // Far off, none is read; without power all are dark; one shot goes dark by itself.
        int read = v.View.DisplayWork.Read;
        _game.FixedCamera = new Transform3D(Basis.Identity, v.ToWorld(new N.Vector3(4f, 60f, 4f)));
        foreach (int x in _drive.Wait(30)) yield return x;
        int far = v.View.DisplayWork.Read;
        foreach (int x in _drive.Wait(60)) yield return x;
        Check(v.View.DisplayWork.Read == far && far > 0, $"from sixty metres off none is read ({v.View.DisplayWork.Read - far} in a second)");
        _game.FixedCamera = null;
        foreach (int x in _drive.Wait(30)) yield return x;
        Check(v.View.DisplayWork.Read > far, "and near again they are");
        bool Lit(string name) => On(name) is { } d && (d.Node.GetInstanceShaderParameter("powered").VariantType == Variant.Type.Nil || (float)d.Node.GetInstanceShaderParameter("powered") > 0);
        Set(hung.Keys.Where(k => k != "sun").All(Lit), "with power not every display is lit");
        v.PowerOn = false;
        foreach (int x in _drive.Wait(30)) yield return x;
        var still = hung.Keys.Where(k => k != "sun" && Lit(k)).ToList();
        Check(still.Count == 0, $"without power every display is dark: {string.Join(", ", still.DefaultIfEmpty("all"))}");
        v.PowerOn = true;
        foreach (int x in _drive.Wait(30)) yield return x;
        // (A living fitting never breaks: it is whole until it is destroyed; owner, 16 Dec.)
        Node3D pane = On("air").Node;
        for (int i = 0; i < 60 && s.TryGet(hung["air"], out Block worn); i++)
        {
            v.Hits.Shot(hung["air"], v.ToWorld(StructureBridge.CellCenter(s, hung["air"])).ToNumerics(), N.Vector3.UnitX, s.MaxHp(worn) * 0.15f, DamageType.Kinetic, wear: true);
            yield return 0;
        }
        foreach (int x in _drive.Wait(60)) yield return x;
        Set(!s.TryGet(hung["air"], out _), "a display shot sixty times still hangs");
        Check(On("air") == null && !IsInstanceValid(pane) && Lit("bay"), $"a display shot out goes, what it showed with it, and the others stay lit (shown still: {On("air") != null || IsInstanceValid(pane)}, another: {Lit("bay")})");
        _watched.Clear();
    }

    // ---- a ship ----------------------------------------------------------------------------------------

    IEnumerable<int> Ship()
    {
        GD.Print("-- a ship, up to orbit --");
        Vessel v = null;
        foreach (int x in _drive.Harness.Ship(ship => v = ship)) yield return x;
        Structure s = v.Structure;
        // On whatever whole upright walls of hers have room before them: this is about what they read, not where they hang.
        Dictionary<string, Int3> hung = new();
        foreach (string kind in new[] { "flight", "air", "power" })
            foreach (var (c, _) in s.Blocks().OrderBy(b => (b.pos.Y, b.pos.Z, b.pos.X)).ToList())
            {
                if (hung.ContainsKey(kind)) break;
                foreach (Dir front in new[] { Dir.NegZ, Dir.PosZ, Dir.PosX, Dir.NegX })
                {
                    BlockType t = s.Catalogue.Type("display-" + kind);
                    var (at, b) = LivingTest.At(s, t, c + front.Vec(), LivingTest.Facing(front));
                    if (Building.Place(s, at, b, GalHack.Claims.Claim.Sleepers) != PlaceError.None) continue;
                    if (Backs.Of(s).Any(o => o.Type == t)) { s.Clear(at); continue; } // (its back to a wall, as every piece's)
                    hung[kind] = at;
                    break;
                }
            }
        v.ApplyEdits();
        foreach (int x in _drive.Wait(60)) yield return x;
        Set(hung.Count == 3, $"displays hang on the {v.Name} only at {string.Join(", ", hung.Select(h => $"{h.Key} at {h.Value}"))}");
        DeviceDraws.Showing On(string name) => v.View.Displays.Where(d => d.Anchor == hung[name]).Select(d => d.Display).FirstOrDefault();

        // How it goes, from where it was a tick ago.
        N.Vector3 last = v.Body.WorldPosition, step = default;
        SurfaceZone zone = v.Zone;
        double Speed()
        {
            N.Vector3 now = v.Body.WorldPosition;
            step = v.Zone == zone && (now - last).Length() < 100f ? (now - last) * (float)Engine.PhysicsTicksPerSecond : v.Body.WorldVelocity;
            (last, zone) = (now, v.Zone);
            return Math.Min(1, step.Length() / v.Flight.Stats.TopSpeed);
        }
        double fastest = 0, highest = 0;
        // The eye: at the seat's own view of the ship it may be further off than a display is read from, so it is held a metre and a half before one.
        float Away() => On("flight") is { } d && GalHack.View.Viewer.Of(v.View) is { } eye ? eye.GlobalPosition.DistanceTo(v.View.GlobalTransform * d.Pane.Middle) : float.NaN;
        void Near()
        {
            if (On("flight") is not { } d) return;
            Transform3D at = v.View.GlobalTransform;
            Vector3 pane = at * d.Pane.Middle, off = (at.Basis * d.Pane.Frame.Basis.Z).Normalized();
            _game.FixedCamera = new Transform3D(Basis.LookingAt(-off, (at.Basis * Vector3.Up).Normalized()), pane + off * 1.5f);
        }
        Watch("flight", () => On("flight"), DisplayFigure.Speed, () => { double q = Speed(); fastest = Math.Max(fastest, q); return q; }, 0.03);
        Watch("flight", () => On("flight"), DisplayFigure.Height, () =>
        {
            if (!v.Zone.HasGround) return -1;
            Vector3 at = v.Body.WorldPosition.ToGodot();
            double up = Math.Clamp((v.AboveGround - v.Body.Shape.FeetBelowOrigin) / 100.0, 0, 1);
            highest = Math.Max(highest, up);
            return up;
        }, 0.02);
        StructurePower p = v.Power;
        double Scale() => (p.GeneratorMW + p.SolarMW) / 0.8;
        Watch("flight", () => On("flight"), DisplayFigure.Charge, () => p.ChargeMJ / p.CapacityMJ, 0.006);
        Watch("flight", () => On("flight"), DisplayFigure.Made, () => Math.Min(1, p.OutputMW / Scale()));
        Watch("flight", () => On("flight"), DisplayFigure.Used, () => Math.Min(1, p.DrawMW / Scale()));
        Watch("flight", () => On("flight"), DisplayFigure.Fuel, () => p.FuelUnits <= 0 ? 0 : Math.Clamp(p.SecondsLeft / 3600, 0, 1));
        Vector3 middle = On("air")?.Pane.Middle ?? Vector3.Zero;
        Watch("air", () => On("air"), DisplayFigure.OutWarm, () => Warm(Outside(v, middle).Temperature));
        Watch("air", () => On("air"), DisplayFigure.OutAir, () => Outside(v, middle) is var e ? Breath(e.Temperature, e.OxygenPercent, e.Toxic) : 0);
        foreach (int x in _drive.Wait(60)) { Near(); yield return x; }
        Agree("the ship standing, the eye a metre and a half before one", Now("flight", "air"));

        // On the way up: looked at every second.
        int looks = 0;
        var off = new List<string>();
        double turnedOff = 0;
        int turns = 0;
        int n = 0;
        foreach (int x in _drive.Harness.ToOrbit())
        {
            Near();
            yield return x;
            if (++n % 60 != 0 || !v.View.Powered || On("flight") == null) continue;
            looks++;
            off.AddRange(Off().Select(o => $"{n / 60} s: {o}"));
            // The way it really moves, against its own nose: from the last tick's step, turned into its frame.
            N.Vector3 way = N.Vector3.Transform(step, N.Quaternion.Conjugate(v.Body.WorldRotation));
            float drift = Of(On("flight"), DisplayFigure.Drift);
            if (new N.Vector2(way.X, way.Z).Length() < 8f || drift < 0) continue;
            double apart = Math.Abs(Math.IEEERemainder(drift - Math.Atan2(way.X, -way.Z) / Math.Tau, 1));
            (turnedOff, turns) = (Math.Max(turnedOff, apart), turns + 1);
        }
        Check(looks >= 5 && off.Count <= looks / 10 && fastest > 0.05 && highest > 0.9,
            $"on the way up to orbit, the eye a metre and a half before one, every display keeps to the game's own values ({looks} looks, a second apart; as fast as {fastest:P0} of its top speed, past {highest * 100:F0} m): {(off.Count == 0 ? "all" : string.Join("; ", off.Take(6)))}");
        Check(turns == 0 || turnedOff < 0.08, $"the dot stands the way it really moves ({turns} looks as it moved over the ground, at most {turnedOff * 360:F0}° out)");
        // From the pilot's own view of the ship, and from before the display.
        _game.FixedCamera = null;
        foreach (int x in _drive.Wait(60)) yield return x;
        int unread = v.View.DisplayWork.Read;
        foreach (int x in _drive.Wait(60)) yield return x;
        GD.Print($"  (in {v.Zone.Name}: the pilot's view is {Away():F1} m from the display, {v.View.DisplayWork.Read - unread} displays read from there in a second)");
        foreach (int x in _drive.Wait(60)) { Near(); yield return x; }
        Exposure space = Outside(v, middle);
        Agree("in space, the eye a metre and a half before one (none is read from past forty)", $"{Now("flight", "air")} (outside {space.Temperature:F0} °C, {space.OxygenPercent:F0} %)");
        Check(On("flight") is { } d && Of(d, DisplayFigure.Height) < 0 && Of(On("air"), DisplayFigure.OutAir) == 0, "in space there is no height to show, and no air outside");
        _game.FixedCamera = null;
        _watched.Clear();
    }

    // ---- what they cost -------------------------------------------------------------------------------------

    /// <summary>Twelve hulls the game rolls at the largest size, whole, one at a time.</summary>
    internal static IEnumerable<Structure> Hulls(Catalogue cat, Random rng)
    {
        var lib = WorldChoice.Library;
        var site = lib.Sites.Values.First(x => x.Parts.Count > 0 && x.Parts[0].Arg("what") == "capital");
        foreach (string role in new[] { "freighter", "warship", "liner", "miner", "carrier", "freighter", "warship", "liner", "miner", "carrier", "freighter", "carrier" })
        {
            ulong seed = (ulong)rng.NextInt64();
            var plan = PoiGenerator.Gen.CapitalHull.Plan(lib.Kits[site.Style], PoiGenerator.Gen.WorldProfile.Parse("mid"), new PoiGenerator.Gen.CapitalHull.Spec(role, "huge", "long"), seed);
            yield return plan.Pieces.Select(q => Slice.Places.HullVessel.Build(plan, q, cat, PoiGenerator.Gen.PoiState.Abandoned, seed, intact: true).Structure).MaxBy(q => q.Count);
        }
    }

    /// <summary>Sets a small room on a structure's roof, over the plating that stands highest, a capacitor in it; that room's low corner.</summary>
    internal static Int3 Roof(Structure s)
    {
        Catalogue cat = s.Catalogue;
        Int3 top = s.Blocks().Where(b => s.TypeOf(b.block).Id.EndsWith("-plated")).MaxBy(b => b.pos.Y).pos, low = top + Int3.UnitY;
        Block wall = Building.Make(s, cat.Type("iron-plated"));
        for (int x = 0; x <= 7; x++)
            for (int y = 0; y <= 5; y++)
                for (int z = 0; z <= 5; z++)
                    if (x is 0 or 7 || y is 0 or 5 || z is 0 or 5) s.Set(low + new Int3(x, y, z), wall);
        var (at, bank) = LivingTest.At(s, cat.Type("capacitor-t1"), low + new Int3(5, 1, 1), LivingTest.Facing(Dir.PosZ));
        s.Set(at, bank);
        return low;
    }

    /// <summary>A structure with that room on its roof (<see cref="Roof"/>), set down over flat ground; and the room's low corner.</summary>
    (Vessel V, Int3 Low) Roofed(Playthrough play, Structure s)
    {
        Int3 low = Roof(s);
        Vector3 spot = play.FlatSpot(_game.Start, 60f, span: 12f) + Vector3.Up * (60f - s.Bounds().min.Y);
        // (The hull has no core: set down as the game sets its wrecks down, and claimed by one.)
        Vessel v = s.Core != null ? Vessel.SpawnBase(_game.Zone, s, spot.ToNumerics(), 0f) : Vessel.SpawnGroundWreck(_game.Zone, s, spot.ToNumerics(), N.Quaternion.Identity);
        if (s.Core == null) Set(v.ClaimWith(low + new Int3(4, 1, 3)) is null, "the hull won't be claimed");
        return (v, low);
    }

    /// <summary>
    /// What ten displays up cost, and what the game's own search for a structure's rooms costs after a change to it (--part=cost --file=FILE.gbp): on that ship, and on the largest hull of
    /// twelve the game rolls at the largest size, whole. On each a small room is set on the roof and the displays hung in it. Told, and no check: no quiet window.
    /// </summary>
    IEnumerable<int> Cost(Playthrough play)
    {
        GD.Print("-- what they cost --");
        Catalogue cat = _game.Zone.Data.Catalogue;
        string file = OS.GetCmdlineUserArgs().First(a => a.StartsWith("--file="))["--file=".Length..];
        Structure ship = GalHack.Structures.Blueprint.Load(System.IO.File.ReadAllText(file), cat, out _), largest = null;
        foreach (Structure hull in Hulls(cat, GalHack.Testing.Rolls.Of(nameof(Cost))))
        {
            if (largest == null || hull.Count > largest.Count) largest = hull;
            yield return 0;
        }
        foreach (Structure s in new[] { ship, largest })
        {
            (Vessel v, Int3 low) = Roofed(play, s);
            Block wall = Building.Make(s, cat.Type("iron-plated"));
            void Hang(string kind, Int3 at, Dir front)
            {
                var (cell, b) = LivingTest.At(s, cat.Type("display-" + kind), low + at, LivingTest.Facing(front));
                PlaceError why = Building.Place(s, cell, b, GalHack.Claims.Claim.Sleepers);
                Set(why == PlaceError.None, $"a {kind} display won't hang: {why}");
            }
            string[] kinds = { "air", "power", "bay", "air" };
            for (int i = 0; i < 4; i++) { Hang(kinds[i], new Int3(1, 2, 1 + i), Dir.PosX); Hang(kinds[3 - i], new Int3(6, 3, 1 + i), Dir.NegX); }
            Hang("flight", new Int3(2, 2, 4), Dir.NegZ);
            Hang("flight", new Int3(4, 3, 4), Dir.NegZ);
            v.ApplyEdits();
            _game.FixedCamera = v.View.GlobalTransform * new Transform3D(Basis.LookingAt(Vector3.Back, Vector3.Up), StructureBridge.CellCenter(s, low + new Int3(3, 2, 1)).ToGodot());
            for (int i = 0; i < 3600 && (v.PendingShapes > 0 || v.View.Waiting > 0); i++) yield return 0;
            void Charge() => v.Power.ChargeMJ = v.Power.CapacityMJ;
            for (int i = 0; i < 180; i++) { Charge(); yield return 0; }
            var (min, max) = s.Bounds();
            GD.Print($"  ({s.Name}: {s.Count} cells of blocks, {(max - min).X + 1} x {(max - min).Y + 1} x {(max - min).Z + 1} m; powered {v.View.Powered}, {v.View.Displays.Count()} displays up)");
            // The displays: read and shown, against none.
            Rid view = _game.GetViewport().GetViewportRid();
            RenderingServer.ViewportSetMeasureRenderTime(view, true);
            var source = v.View.DisplaySource;
            for (int turn = 0; turn < 6; turn++)
            {
                bool up = turn % 2 == 0;
                v.View.DisplaySource = up ? source : null;
                foreach (var (_, d) in v.View.Displays) d.Node.Visible = up;
                for (int i = 0; i < 30; i++) { Charge(); yield return 0; }
                var was = v.View.DisplayWork;
                double process = 0, physics = 0, cpu = 0, gpu = 0;
                for (int i = 0; i < 240; i++)
                {
                    Charge();
                    yield return 0;
                    process += Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000 / 240;
                    physics += Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000 / 240;
                    cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(view) / 240;
                    gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(view) / 240;
                }
                var now = v.View.DisplayWork;
                GD.Print($"  ({(up ? "up  " : "none")}: frames {process:F2} ms, ticks {physics:F2} ms, drawing {cpu:F2} ms and {gpu:F2} ms on the card; {now.Read - was.Read} displays read in {now.Ms - was.Ms:F3} ms over 240 frames)");
            }
            v.View.DisplaySource = source;
            // The game's own search for its rooms, after a change to it: the same map and the same search, timed here, and the ticks that waited for the game's own.
            TickJobs.Reset();
            Int3 one = low + new Int3(7, 4, 4);
            for (int change = 1; change <= 4; change++)
            {
                if (s.Has(one)) s.Clear(one); else s.Set(one, wall);
                long at = Stopwatch.GetTimestamp(), had = GC.GetAllocatedBytesForCurrentThread();
                var cells = new CellMap(s);
                double asked = Stopwatch.GetElapsedTime(at).TotalMilliseconds;
                long map = GC.GetAllocatedBytesForCurrentThread() - had;
                var job = System.Threading.Tasks.Task.Run(() =>
                {
                    long from = Stopwatch.GetTimestamp(), before = GC.GetAllocatedBytesForCurrentThread();
                    GalHack.Structures.Rooms.Detect(cells);
                    return (Stopwatch.GetElapsedTime(from).TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - before);
                });
                while (!job.IsCompleted) yield return 0;
                GD.Print($"  (change {change}: the game's own rooms {job.Result.TotalMilliseconds:F2} ms on a worker, {job.Result.Item2 / 1048576.0:F2} MB; the map for it {asked:F3} ms on the tick, {map / 1024.0:F1} KB)");
                v.ApplyEdits();
                foreach (int x in _drive.Wait(60)) yield return x;
            }
            GD.Print($"  (as the game ran it for those changes: {TickJobs.ByName})");
            _game.FixedCamera = null;
            _game.Zone.Remove(v);
            foreach (int x in _drive.Wait(30)) yield return x;
        }
    }
}
