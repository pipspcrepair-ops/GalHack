using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using Planets.Gen;
using Slice.Items;
using Slice.Places;
using Slice.Player;
using Slice.Ui;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using S = GalHack.Structures;

namespace Slice.Tests;

/// <summary>
/// What a wreck comes apart into (T4.3; owner, 4 Dec: a block attached to our core comes off whole, one attached to none comes
/// back as its construction components; owner, 16 Dec: a broken device gives what its health leaves, on our core too), with the tool in hand and the trigger held, on the ground and then in the start world's
/// orbit: an undamaged warp drive off a hull with no core gives its bill and never a drive, and off the same hull claimed with a
/// core it comes off whole at the first blast. On the ground, also: an iron plated block takes about half a minute (owner, 23 Dec:
/// "we can slowly consume them"), half worn half as long for half its components, the
/// work kept on it when the trigger is let go; a force field and a deco piece give their components, and a container's contents
/// are kept. Printed: how long every device takes, and each hand tool's ore a minute off a wreck's plating beside its own mining of
/// iron ore. The hulls are set down by the test (printed), the tools given, the sleeper's health kept full, calm weather, creatures
/// held still.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/WreckTest.tscn [-Extra '--seed=N','--type=K']
/// </summary>
public partial class WreckTest : FocusScene
{
    protected override double WatchdogMinutes => 20;

    const string Drive = "warp-drive-t1", Plated = "iron-plated";

    Game.Game _game;
    ItemCatalogue Items => _game.Zone.Data.Items;
    Driver Hands => Play.Drive;

    /// <summary>Set-up (printed): the sleeper's health kept full (thin air, a slip into a pit): this is about the wreck.</summary>
    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);
        if (_game != null && IsInstanceValid(_game) && _game.Suit is { } suit && !suit.Dead) suit.Vitals.Health = suit.Sim.Data.Vitals.Health.Max;
    }

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        Quiet(_game);
        GD.Print("  (set-up: the sleeper's health kept full)");
        foreach (int x in ToolInHand(Play, byDrag: false)) yield return x;
        foreach (int x in StandAt(_game, Play.FlatSpot(_game.Start, 40f, span: 12f))) yield return x;
        foreach (int x in DriveOff("on the ground")) yield return x;
        foreach (int x in Broken()) yield return x;
        foreach (int x in Plate()) yield return x;
        foreach (int x in Others()) yield return x;
        Seconds();
        foreach (int x in Rates()) yield return x;
        foreach (int x in InHand("sleeper-tool")) yield return x;
        // Up into orbit in a ship of the harness's, stopped, out of the seat and set down clear of its hull.
        _game.FreePower = true;
        foreach (int x in Hands.Harness.ToOrbit()) yield return x;
        Vessel ship = _game.Survivor.Seated;
        Vector3 held = ship.Body.InParentPosition.ToGodot(); // (brought to a stop first: let go, it holds its course and carries on away)
        string Going() => $"{ship.Body.InParentVelocity.Length():F1} m/s, its bank at {100 * ship.Power.ChargeMJ / ship.Power.CapacityMJ:F0}%";
        string up = Going();
        ulong from = Engine.GetPhysicsFrames();
        foreach (int x in Hands.Pilot.FlyTo(ship, () => held, 40f, 180f)) yield return x;
        GD.Print($"  (set-up: up in orbit the ship went {up}; stopped {(Engine.GetPhysicsFrames() - from) / 60f:F0} s on, {Going()})");
        if (ship.Body.InParentVelocity.Length() > 1f) { Fail($"set-up: the ship never stopped in orbit: {Going()}"); yield break; }
        foreach (int x in Hands.Tap(Key.F)) yield return x;
        foreach (int x in Hands.Wait(30)) yield return x;
        if (_game.Survivor.Seated != null) { Fail("set-up: the sleeper never left the seat in orbit"); yield break; }
        // Out of the seat they are still in its cabin: put past the farthest of its hull the way they look, so nothing of it is between them and a wreck set down ahead.
        Vector3 ahead = (_game.Survivor.WorldLook() with { Y = 0f }).Normalized(), inside = _game.Survivor.WorldFeet;
        float past = ship.Structure.Cells().Max(c => (ship.ToWorld(PhysicsSandbox.Bridges.StructureBridge.CellCenter(ship.Structure, c.Item1)) - inside).Dot(ahead)) + 4f;
        _game.Survivor.PlaceOutside((inside + ahead * past).ToNumerics());
        GD.Print($"  (set-up: put outside the ship, {past:F0} m ahead of where they stood in it)");
        foreach (int x in Hands.Wait(40)) yield return x;
        foreach (int x in Hands.Pilot.Stop()) yield return x;
        foreach (int x in DriveOff("in orbit")) yield return x;
        _game.QueueFree();
        yield return 0;
    }

    // ---- The hulls ------------------------------------------------------------------------------

    /// <summary>A hull with no core set down this far ahead, its blocks side by side to the eye: lying on the ground as a crashed one does, or adrift at eye height as a derelict is.</summary>
    Vessel SetDown(S.Structure s, float off = 5f)
    {
        s.DirtyChunks.Clear();
        Vector3 look = _game.Survivor.WorldLook(), feet = _game.Survivor.WorldFeet;
        float bearing = MathF.Atan2(look.Z, look.X);
        if (_game.Zone.HasGround) bearing = TestRows.Levelest(_game, bearing, off);
        var ahead = new Vector3(MathF.Cos(bearing), 0f, MathF.Sin(bearing));
        var along = new Vector3(-ahead.Z, 0f, ahead.X);
        Vector3 spot = feet + ahead * off - along * 2f; // (its middle, two cells along it, straight ahead)
        N.Quaternion turn = N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitY, -(bearing + MathF.PI / 2f));
        Vessel v;
        if (_game.Zone.HasGround)
        {
            float top = Enumerable.Range(0, 81).Max(i => _game.Zone.Grounds.Natural(spot.X + along.X * 2f + i % 9 - 4, spot.Z + along.Z * 2f + i / 9 - 4));
            v = Vessel.SpawnGroundWreck(_game.Zone, s, new N.Vector3(spot.X, MathF.Max(top, feet.Y) + 0.7f, spot.Z), turn);
            foreach (var (p, _) in s.Blocks()) v.ClearGround(p);
        }
        else v = Vessel.SpawnDerelict(_game.Zone, s, spot.ToNumerics(), turn);
        GD.Print($"  (set-up: {s.Name}, {s.Count} blocks and no core, set down {off:F0} m off)");
        return v;
    }

    S.Structure Hull(string name, int wide, int high)
    {
        var s = new S.Structure(_game.Zone.Data.Catalogue) { Name = name };
        for (int x = 0; x < wide; x++) for (int y = 0; y < high; y++) s.Set(new S.Int3(x, y, 0), S.Building.Make(s, s.Catalogue.Type(Plated)));
        return s;
    }

    /// <summary>A device stood on the hull at the first place it joins.</summary>
    static S.Int3 Stand(S.Structure s, string type)
    {
        S.Block b = S.Building.Make(s, s.Catalogue.Type(type));
        for (int y = 1; y < 4; y++) for (int x = 0; x < 5; x++) for (int z = 0; z < 5; z++)
            foreach (int side in new[] { z, -z })
                if (S.Building.Place(s, new S.Int3(x, y, side), b, GalHack.Claims.Claim.None) == S.PlaceError.None) return new S.Int3(x, y, side);
        throw new InvalidOperationException($"set-up: no place on the hull takes {type}");
    }

    /// <summary>Where a device's middle is, now and after it is gone.</summary>
    static Func<Vector3> Middle(Vessel v, S.Int3 at)
    {
        N.Vector3 middle = PhysicsSandbox.Bridges.StructureBridge.BlockCenter(v.Structure, at, v.Structure.Get(at));
        return () => v.ToWorld(middle);
    }

    // ---- Taking apart -----------------------------------------------------------------------------

    /// <summary>All the sleeper has: the bag, and what was set down beside them for want of room.</summary>
    Bill Have()
    {
        Bill all = _game.Pack.Storage.Contents.Clone();
        foreach (var l in _game.Zone.Loot.All) all.Add(l.Grid.Storage.Contents);
        return all;
    }

    string Say(Bill b) => b.IsEmpty ? "nothing" : Items.Describe(b);

    /// <summary>One take-apart: the seconds from the first blast to the last, the blasts, what it gave, and what the aim said of it before.</summary>
    sealed record Work(double Seconds, int Blasts, Bill Got, string Said);

    IEnumerable<int> Apart(Vessel v, Func<Vector3> at, Func<bool> gone, Action<Work> done, float seconds = 40f)
    {
        foreach (int x in Hands.LookAt(at(), 10)) yield return x;
        string said = _game.Builder.Verdict;
        Bill had = Have();
        int shots = _game.Tool.Shots, ticks = 0, first = -1;
        while (ticks < seconds * 60f && !gone())
        {
            Hands.Face(at());
            _game.Controls.Primary = true;
            UpToIt();
            yield return 0;
            ticks++;
            if (first < 0 && _game.Tool.Shots > shots) first = ticks;
        }
        _game.Controls.ReleaseAll();
        int blasts = _game.Tool.Shots - shots;
        foreach (int x in Hands.Wait(25)) yield return x;
        done(new Work((ticks - Math.Max(first, 0)) / 60.0, blasts, Have().Minus(had), said));
    }

    /// <summary>A tool that works by touch is walked up to what it is to work, and on after it as that goes.</summary>
    void UpToIt() => _game.Controls.Hold(Key.W, _game.Zone.Data.Rules.Tool.TierOf(_game.Tool.ItemId).Work == Slice.Game.SliceRules.ToolWork.Touch && _game.Tool.Met == null);

    /// <summary>STAGING: what is worked off a wreck's block so far, so that three blasts more bring it away (its pace is <see cref="Plate"/>'s to show).</summary>
    void Nearly(Vessel v, S.Int3 cell)
    {
        var tool = _game.Zone.Data.Rules.Tool;
        v.Structure.TryGetBlock(cell, out S.Int3 anchor, out S.Block b);
        v.Hits.Worked[anchor] = b.Hp - 2.5f * tool.Lightning.BlockPerSecond * tool.ShotInterval;
    }

    void Clear(Vessel v)
    {
        if (_game.Zone.Vessels.Contains(v)) _game.Zone.Remove(v);
        foreach (var l in _game.Zone.Loot.All.ToList()) l.Grid.Storage.Contents.ToList().ForEach(kv => l.Grid.Storage.Remove(kv.Key, kv.Value));
        foreach (var (id, n) in _game.Pack.Storage.Contents.ToList()) if (!_game.Zone.Data.Rules.Tool.Tiers.ContainsKey(id)) _game.Pack.Remove(id, n);
    }

    /// <summary>The same drive on the same hull twice: the wreck with no core, then claimed with a core of ours.</summary>
    IEnumerable<int> DriveOff(string where)
    {
        GD.Print($"-- a warp drive off a wreck {where} --");
        foreach (bool ours in new[] { false, true })
        {
            S.Structure s = Hull($"a wreck with a warp drive {where}", 5, 1);
            S.Int3 cell = Stand(s, Drive);
            Bill bill = Items.Blocks.For(Drive);
            string item = Items.BlockItem(Drive).Id;
            Vessel v = SetDown(s);
            foreach (int x in Hands.Wait(20)) yield return x;
            string refused = ours ? v.ClaimWith(new S.Int3(-1, 0, 0)) : null;
            if (refused != null) { Fail($"set-up: the wreck {where} wasn't claimed ({refused})"); yield break; }
            foreach (int x in Hands.Wait(10)) yield return x;
            Work w = null;
            Func<Vector3> at = Middle(v, cell);
            if (!ours) Nearly(v, cell);
            foreach (int x in Apart(v, at, () => !s.Has(cell), r => w = r)) yield return x;
            bool gone = !s.Has(cell);
            GD.Print($"  {(ours ? "claimed" : "no core")}: {w.Seconds:F1} s, {w.Blasts} blasts, gave {Say(w.Got)}; the aim said '{w.Said}'");
            if (!ours)
                Check(gone && w.Got.Equals(bill) && w.Got[item] == 0 && w.Said.EndsWith($"+{Items.Describe(bill, 3)}"),
                    $"{where}, an undamaged warp drive off a wreck with no core comes apart into its bill, never a drive: {Say(w.Got)} of {Say(bill)} (gone {gone}; the aim said '{w.Said}'; {_game.Survivor.WorldEye().DistanceTo(at()):F1} m off)");
            else
                Check(gone && w.Blasts == 1 && w.Got.Equals(Bill.Of((item, 1))) && w.Said.EndsWith($"+1 {Items.Item(item).Name}"),
                    $"{where}, off the same wreck claimed with a core of ours the drive comes off whole at the first blast: {Say(w.Got)} in {w.Blasts} blasts (gone {gone}; the aim said '{w.Said}')");
            Clear(v);
            foreach (int x in Hands.Wait(5)) yield return x;
        }
    }

    /// <summary>
    /// A broken device on a wreck claimed with a core of ours: picked up, it comes back as the components left in it by its health, and only
    /// mended does it come back as itself (owner, 6 and 16 Dec).
    /// </summary>
    IEnumerable<int> Broken()
    {
        GD.Print("-- a broken warp drive off a claimed wreck --");
        string item = Items.BlockItem(Drive).Id;
        Bill bill = Items.Blocks.For(Drive);
        foreach (bool mended in new[] { false, true })
        {
            S.Structure s = Hull($"a claimed wreck with a {(mended ? "mended" : "broken")} warp drive", 5, 1);
            S.Int3 cell = Stand(s, Drive);
            s.Break(cell);
            Vessel v = SetDown(s);
            foreach (int x in Hands.Wait(20)) yield return x;
            if (v.ClaimWith(new S.Int3(-1, 0, 0)) is string refused) { Fail($"set-up: the wreck wasn't claimed ({refused})"); yield break; }
            if (mended) { S.Building.Repair(s, cell, 1f); v.ApplyEdits(); } // STAGING: the mending itself, free
            foreach (int x in Hands.Wait(10)) yield return x;
            S.Block b = s.Get(cell);
            float health = b.Hp / s.StatsOf(b).MaxHp;
            if (b.Broken == mended || health > 0.26f != mended) { Fail($"set-up: the drive is {(b.Broken ? "broken" : "sound")} at {health:P0}"); yield break; }
            // By its health: of each common part that share, never under one; of its rare parts one.
            var common = bill.Where(kv => Items.Item(kv.Key).Rarity < Rarity.Rare).ToDictionary(kv => kv.Key, kv => Math.Max(1, (int)(kv.Value * health + 1e-4)));
            Work w = null;
            foreach (int x in Apart(v, Middle(v, cell), () => !s.Has(cell), r => w = r)) yield return x;
            int rare = w.Got.Where(kv => kv.Key != item && !common.ContainsKey(kv.Key)).Sum(kv => kv.Value);
            string said = $"{Say(w.Got)} of {Say(bill)} at {health:P0} of its health, in {w.Blasts} blasts";
            if (mended) Check(!s.Has(cell) && w.Blasts == 1 && w.Got.Equals(Bill.Of((item, 1))), $"mended, a drive that was broken comes off a wreck of ours as itself: {said}");
            else Check(!s.Has(cell) && w.Blasts == 1 && w.Got[item] == 0 && common.All(kv => w.Got[kv.Key] == kv.Value) && rare <= 1,
                $"a broken drive off a wreck of ours comes back as the components left in it by its health, never itself: {said}");
            Clear(v);
            foreach (int x in Hands.Wait(5)) yield return x;
        }
    }

    /// <summary>An iron plated block: about half a minute with the Sleeper tool, half worn half as long for half its components, and the work stays on it when the trigger is let go.</summary>
    IEnumerable<int> Plate()
    {
        GD.Print("-- an iron plated block off a wreck --");
        S.Structure s = Hull("a wreck's row", 5, 1);
        Vessel v = SetDown(s);
        foreach (int x in Hands.Wait(20)) yield return x;
        Bill bill = Items.Blocks.For(Plated);
        Work whole = null, worn = null;
        S.Int3 a = new(0, 0, 0), b = new(1, 0, 0);
        foreach (int x in Apart(v, () => TestRows.FaceOf(_game, v, a), () => !s.Has(a), r => whole = r, 60f)) yield return x;
        Check(!s.Has(a) && whole.Seconds is > 28 and < 36 && whole.Got.Equals(bill),
            $"an iron plated block on no core comes apart in about 32 s of the Sleeper tool ({whole.Seconds:F2} s, {whole.Blasts} blasts) into {Say(whole.Got)}");
        // Half its hit points gone, and let go of for two seconds half way.
        v.Hits.Heal(b, s.StatsOf(s.Get(b)).MaxHp * 0.5f);
        GD.Print("  (set-up: the next block set to half its hit points)");
        var half = new Bill(bill.Select(kv => KeyValuePair.Create(kv.Key, kv.Value / 2))); // (what is left in it, armour rounded down: owner, 6 Dec, "Go with A")
        Work part = null;
        int from = _game.Tool.Shots;
        foreach (int x in Apart(v, () => TestRows.FaceOf(_game, v, b), () => !s.Has(b) || _game.Tool.Shots - from >= 3, r => part = r, 10f)) yield return x;
        var shown = _game.Tool.BlockHealth;
        foreach (int x in Hands.Wait(95)) yield return x;
        foreach (int x in Apart(v, () => TestRows.FaceOf(_game, v, b), () => !s.Has(b), r => worn = r, 60f)) yield return x;
        Bill both = part.Got.Clone();
        both.Add(worn.Got);
        Check(!s.Has(b) && whole.Blasts > 1 && Math.Abs((part.Blasts + worn.Blasts) * 2 - whole.Blasts) <= 2 && both.Equals(half) && shown is { } h && h.Hp < h.Max && h.Hp > 0f,
            $"half worn it takes half the blasts for half its components, and what was done stays on it when the trigger is let go ({part.Blasts} and {worn.Blasts} against {whole.Blasts}; {Say(both)} of {Say(bill)}; the visor at {shown?.Hp:F0} of {shown?.Max:F0} between)");
        Clear(v);
        foreach (int x in Hands.Wait(5)) yield return x;
    }

    /// <summary>A force field, a deco piece and a container with things in it, each on a wreck with no core.</summary>
    IEnumerable<int> Others()
    {
        GD.Print("-- a field, a deco piece and a full container off a wreck --");
        const string Field = "force-field-t1";
        S.Structure s = Hull("a wreck with a field", 5, 4);
        for (int x = 1; x < 4; x++) for (int y = 1; y < 3; y++) s.Clear(new S.Int3(x, y, 0));
        var f = new S.ForceField(new S.Int3(1, 1, 0), new S.Int3(3, 2, 0), 2, Field);
        for (int i = 0; i < 4; i++) s.Set(f.Corner(i), S.Building.Make(s, ForceFields.Emitter(s.Catalogue), null, f.CornerRot(i)));
        s.Fields.Add(f);
        Vessel v = SetDown(s);
        foreach (int x in Hands.Wait(20)) yield return x;
        // An upper corner's bracket, in against the frame, seen through the opening.
        S.Int3 corner = Enumerable.Range(0, 4).Select(f.Corner).First(c => c.Y == 2 && c.X == 3);
        Work w = null;
        Vector3 hub = v.ToWorld(PhysicsSandbox.Bridges.StructureBridge.CellCenter(s, corner) + new N.Vector3(0.45f, 0.45f, 0f) * s.Grid.CellSize);
        Nearly(v, corner);
        foreach (int x in Apart(v, () => hub, () => s.Fields.Count == 0, r => w = r)) yield return x;
        Bill parts = Items.Item(Field).Recipe.InputsFor(1);
        Check(s.Fields.Count == 0 && w.Got.Equals(parts),
            $"a force field on a wreck comes down into its components: {Say(w.Got)} of {Say(parts)} ({w.Blasts} blasts; the aim said '{w.Said}')");
        Clear(v);
        foreach (int x in Hands.Wait(5)) yield return x;

        s = Hull("a wreck with a locker's worth of ore", 5, 1);
        S.Int3 box = Stand(s, "container-t1");
        v = SetDown(s);
        foreach (int x in Hands.Wait(20)) yield return x;
        v.Storage.Add("iron-ore", 40);
        if (v.Storage.Count("iron-ore") != 40) Fail($"set-up: the wreck's container took {v.Storage.Count("iron-ore")} of 40 iron ore");
        Bill want = Items.Blocks.For("container-t1");
        want.Add("iron-ore", 40);
        Func<Vector3> at = Middle(v, box);
        Nearly(v, box);
        foreach (int x in Apart(v, at, () => !s.Has(box), r => w = r)) yield return x;
        Check(!s.Has(box) && w.Got.Equals(want), $"a container on a wreck comes apart into its components and what it held is kept: {Say(w.Got)} of {Say(want)}");

        // A wall piece set on the row's end.
        S.Int3 under = new(0, 0, 0);
        Vector3 face = TestRows.FaceOf(_game, v, under);
        foreach (int x in Hands.LookAt(face, 10)) yield return x;
        var plan = _game.Builder.PlanDeco(v, Decor.Shared.Catalogue.Piece("junction-box"), _game.Builder.TargetCell, _game.Builder.PlaceCell, 0);
        DecoPlaced placed = plan.Why == null ? v.AddDeco("junction-box", _game.Builder.PlaceCell, 0, plan.Cells, plan.Local) : null;
        if (placed == null) Fail($"set-up: no deco piece fitted on the wreck ({plan.Why})");
        if (placed != null) placed.Worn = (Decor.Shared.Catalogue.Piece("junction-box").Hp is > 0 and var hp ? hp : 120f) - 3f; // (STAGING: as Nearly)
        Bill deco = Items.Blocks.For(DecoCatalogue.UniversalBlock);
        foreach (int x in Apart(v, () => face, () => placed == null || !v.Decos.Contains(placed), r => w = r)) yield return x;
        Check(placed != null && !v.Decos.Contains(placed) && s.Has(under) && w.Got.Equals(deco),
            $"a deco piece on a wreck comes apart into its block's components: {Say(w.Got)} of {Say(deco)} ({w.Blasts} blasts; the aim said '{w.Said}')");
        Clear(v);
        foreach (int x in Hands.Wait(5)) yield return x;
    }

    // ---- How fast ------------------------------------------------------------------------------------

    /// <summary>Printed: how long the Sleeper tool takes over each device there is, the slowest first.</summary>
    void Seconds()
    {
        var tool = _game.Zone.Data.Rules.Tool;
        float blast = tool.Lightning.BlockPerSecond * tool.ShotInterval * tool.TierOf("sleeper-tool").Shot;
        var all = _game.Zone.Data.Catalogue.Types.Where(t => t is { IsArmor: false, IsCore: false }).Select(t => (t.Id, Time: MathF.Ceiling(t.Hp / blast) * tool.ShotInterval)).OrderByDescending(t => t.Time).ToList();
        GD.Print($"  (seconds a device with the Sleeper tool, {all.Count} in all, {all.Count(t => t.Time > 120f)} over 120: {string.Join(", ", all.Select(t => $"{t.Id} {t.Time:F1}"))})");
    }

    /// <summary>A hand tool in hand, given and put straight on the toolbar.</summary>
    IEnumerable<int> InHand(string tool)
    {
        PlayerInventory pack = _game.Pack;
        if (!pack.Has(tool)) { pack.Add(tool, 1); GD.Print($"  (set-up: {Items.Item(tool).Name} given)"); }
        pack.Grid.Reconcile();
        int slot = Enumerable.Range(0, PlayerInventory.ToolbarSlots).FirstOrDefault(i => pack.Grid[i].Item == tool, -1);
        if (slot < 0)
        {
            slot = Enumerable.Range(0, PlayerInventory.ToolbarSlots).First(i => pack.Grid[i].IsEmpty);
            ItemGrid.Move(pack.Grid, Play.BagSlotOf(tool), pack.Grid, slot, 1);
        }
        foreach (int x in Play.Select(slot)) yield return x;
        foreach (int x in Hands.Wait(10)) yield return x;
        if (_game.Tool.ItemId != tool || _game.Tool.Mode != ToolMode.Gather) Fail($"set-up: {tool} isn't in hand to gather ({_game.Tool.ItemId}, {_game.Tool.Mode})");
    }

    /// <summary>
    /// Each hand tool: ore a minute off a wreck's plating (what it gave turned back into raw ore through the recipes, over the time
    /// from the first blast to the last, the trigger held across two blocks), beside the iron ore a minute it digs out of a deposit
    /// (the trigger held from the ground's surface: over all of it, and from its first ore on).
    /// </summary>
    IEnumerable<int> Rates()
    {
        GD.Print("-- ore a minute: a wreck's plating beside the tool's own mining --");
        var rates = new List<(string Tool, double Strip, double Mine)>();
        Vector3 site = _game.Survivor.WorldFeet;
        foreach (string tool in _game.Zone.Data.Rules.Tool.Tiers.OrderBy(t => t.Value.Rate).Select(t => t.Key))
        {
            foreach (int x in StandAt(_game, site)) yield return x;
            foreach (int x in InHand(tool)) yield return x;
            S.Structure s = Hull("a wreck's wall", 2, 1);
            Vessel v = SetDown(s);
            foreach (int x in Hands.Wait(20)) yield return x;
            S.Int3? Next() => s.Count == 0 ? null : s.Blocks().Select(b => b.pos).OrderBy(p => -p.Y).ThenBy(p => p.X).First();
            Vector3 last = v.ToWorld(N.Vector3.Zero);
            Work w = null;
            foreach (int x in Apart(v, () => Next() is S.Int3 p ? last = TestRows.FaceOf(_game, v, p) : last, () => s.Count == 0, r => w = r, 120f)) yield return x;
            double ore = Items.Graph.RawCost(w.Got).Values.Sum(), strip = ore / Math.Max(w.Seconds, 1 / 60.0) * 60;
            if (s.Count > 0) Fail($"set-up: {tool} left {s.Count} of the wall's blocks");
            Clear(v);

            double mine = 0, all = 0;
            foreach (int x in Mine(tool, (a, b) => (mine, all) = (a, b))) yield return x;
            rates.Add((tool, strip, mine));
            GD.Print($"  {Items.Item(tool).Name}: stripping {strip:F0} ore a minute ({ore:F0} raw off 2 blocks in {w.Seconds:F1} s), mining {mine:F0} ({all:F0} with the ground over it); {strip / Math.Max(mine, 1):F2} times its mining");
        }
        if (rates.Count != 3 || rates.Any(r => r.Mine <= 0)) Fail($"set-up: {rates.Count} tools timed, {rates.Count(r => r.Mine <= 0)} with no ore mined");
        foreach (int x in StandAt(_game, site)) yield return x; // (out of the last one's hole: what comes after walks to its ship)
    }

    /// <summary>The trigger held at an iron deposit from the ground over it: the ore a minute from the first ore to the last, and over the whole dig.</summary>
    IEnumerable<int> Mine(string tool, Action<double, double> done)
    {
        float Rough(Vector3 at) => Enumerable.Range(0, 8).Max(k => MathF.Abs(_game.Zone.Grounds.Natural(at.X + MathF.Cos(k * 0.785f) * 4f, at.Z + MathF.Sin(k * 0.785f) * 4f) - _game.Zone.Grounds.Natural(at.X, at.Z)));
        float world = (float)Math.Max(_game.Zone.Planet.Width, _game.Zone.Planet.Height);
        string ore = _game.Tool.OreOf(DepositKind.Iron).Id;
        var near = Play.Deposits(DepositKind.Iron, world).DistinctBy(at => ((int)at.X / 8, (int)at.Z / 8)).Where(at => Play.NearestOre(at, at, DepositKind.Iron) != null).Take(12).OrderBy(at => Play.Hollowed(_game.Zone.Grounds.NaturalAt(at.X, at.Z), 4f)).ThenBy(at => Rough(at) > 1.5f)
            .ThenBy(at => _game.Zone.Grounds.Natural(at.X, at.Z) - at.Y).ToList();
        foreach (Vector3 bed in near)
        {
            foreach (int x in StandAt(_game, bed + new Vector3(2.5f, 0f, 0f))) yield return x;
            Vector3 at = _game.Zone.Planet.NearestCopy(bed, _game.Survivor.WorldFeet);
            // The hard ground and the ore: 45 s at most, or a hundred and fifty ore.
            int had = _game.Tool.Gathered.GetValueOrDefault(ore), got = 0, before = 0, first = 0, last = 0, t = 0;
            Vector3? target = null;
            for (; t < 45 * 60 && got < 150 && t - Math.Max(last, 600) < 300; t++)
            {
                if (t % 6 == 0) target = Play.NearestOre(at, _game.Survivor.WorldEye(), DepositKind.Iron);
                if (target is not Vector3 p) break;
                Hands.Face(p);
                _game.Controls.Primary = true;
                UpToIt();
                yield return 0;
                int now = _game.Tool.Gathered.GetValueOrDefault(ore) - had;
                if (now == got) continue;
                if (first == 0) (first, before) = (t, now);
                (got, last) = (now, t);
            }
            _game.Controls.ReleaseAll();
            yield return 0;
            foreach (string id in new[] { ore, "stone" }) if (_game.Pack[id] > 0) _game.Pack.Remove(id, _game.Pack[id]);
            GD.Print($"  (mining with {tool} at {at}, {_game.Zone.Grounds.Natural(at.X, at.Z) - at.Y:F1} m down: {got} ore in {last / 60.0:F1} s, the first at {first / 60.0:F1} s)");
            if (got < 60) continue;
            done((got - before) * 3600.0 / (last - first), got * 3600.0 / last);
            yield break;
        }
    }
}
