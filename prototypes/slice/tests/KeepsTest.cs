using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Deco;
using GalHack.Deco.Engine;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Items.Bridge;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Construction;
using Slice.Game;
using Slice.Orbit;
using Slice.Places;
using Slice.Player;
using Slice.Vessels;
using Slice.Worlds;
using GalHack.Testing;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// What a blueprint, and the record of a world put away, keep of a structure besides its blocks: a force field over an opening and the deco
/// pieces set on a floor, a wall and a ceiling, each turned and painted. A room with both is put away and brought back; saved as a
/// blueprint, costed, loaded and saved again; set down whole in Creative; and built from the bag in Survival, on a fresh random world.
/// Then thin pieces that belong at a wall, each where the blocks behind it put it: when set, once those blocks have changed, and after its world was put away.
///
/// Run: G:\GalHack\.tools\queue\test-q.ps1 -Project prototypes/slice -Scene res://tests/KeepsTest.tscn
/// Pictures of the room before and after each: -- --shots=&lt;folder&gt; (windowed).
/// </summary>
public partial class KeepsTest : FocusScene
{
    Game.Game _game;
    Driver _drive;
    readonly string _shots = Arg("shots");

    protected override double WatchdogMinutes => 8;

    protected override IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = World };
        AddChild(_game);
        _drive = new Driver(_game);
        var play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        foreach (int x in play.MakeTool()) yield return x;
        foreach (int x in Kept(play.FlatSpot(_game.Start, 30f, Rolled.Next(6), span: 12f))) yield return x;
        foreach (int x in Copied(play, play.FlatSpot(_game.Start, 30f, Rolled.Next(6), span: 12f))) yield return x;
        foreach (int x in Backed(play.FlatSpot(_game.Start, 30f, Rolled.Next(6), span: 16f))) yield return x;
    }

    // ---- The room's deco pieces -------------------------------------------------------------------

    /// <summary>
    /// STAGING: a piece on the room's floor, one on a wall and one on the ceiling, any of the catalogue's that fit, each on its own cell and
    /// turn, a coat on two of its sides.
    /// </summary>
    void Dress(Vessel v)
    {
        var walls = (Lo: new Int3(1, 1, 1), Hi: new Int3(6, 4, 4));
        var paints = new[] { Paint.Solid(0xc1121f), Paint.Solid(0x2a6f97) with { Pattern = Pattern.Hazard, Grime = 2 } };
        var said = new List<string>();
        foreach (var (target, place) in new[] { (new Int3(1, 0, 1), new Int3(1, 1, 1)), (new Int3(3, 2, 5), new Int3(3, 2, 4)), (new Int3(5, 5, 2), new Int3(5, 4, 2)) })
        {
            DecoMount mount = place.Y > target.Y ? DecoMount.Floor : place.Y < target.Y ? DecoMount.Ceiling : DecoMount.Wall;
            foreach (DecoPiece piece in Decor.Shared.Catalogue.Pieces.Where(p => p.Mount == mount).OrderBy(_ => Rolled.Next()))
            {
                int turns = mount == DecoMount.Wall ? 0 : Rolled.Next(4);
                var plan = _game.Builder.PlanDeco(v, piece, target, place, turns);
                if (plan.Why != null || !plan.Cells.All(c => c.X >= walls.Lo.X && c.X <= walls.Hi.X && c.Y >= walls.Lo.Y && c.Y <= walls.Hi.Y && c.Z >= walls.Lo.Z && c.Z <= walls.Hi.Z)) continue;
                DecoPlaced d = v.AddDeco(piece.Id, place, plan.Yaw, plan.Cells, plan.Local, on: Dirs.Closest((place - target).ToVector3()));
                foreach (Paint coat in paints) v.PaintDeco(d, (Dir)Rolled.Next(6), coat);
                said.Add($"{piece.Id} at {place}, {turns} quarter turns");
                break;
            }
        }
        GD.Print($"  (set-up: {string.Join("; ", said)})");
    }

    /// <summary>What is wrong with a structure's pieces against how they stood: each piece's cell, turn, place in the structure and six coats; empty when they are the same.</summary>
    static string Undone(IReadOnlyList<DecoPlaced> stood, Vessel now)
    {
        if (now == null) return "no structure";
        var wrong = new List<string>();
        if (now.Decos.Count != stood.Count) wrong.Add($"{now.Decos.Count} pieces of {stood.Count}");
        foreach (DecoPlaced was in stood)
        {
            DecoPlaced d = now.Decos.FirstOrDefault(o => o.Anchor == was.Anchor);
            if (d == null) { wrong.Add($"no {was.Piece} at {was.Anchor}"); continue; }
            if (d.Piece != was.Piece) wrong.Add($"{d.Piece} for {was.Piece}");
            if (!d.Cells.SequenceEqual(was.Cells) || !d.Node.Transform.IsEqualApprox(was.Node.Transform)) wrong.Add($"{was.Piece} stands elsewhere or turned");
            if (!d.Coats.SequenceEqual(was.Coats)) wrong.Add($"{was.Piece} painted otherwise");
        }
        return string.Join(", ", wrong);
    }

    /// <summary>The room from inside, from the corner of it by its opening, when pictures are asked for.</summary>
    IEnumerable<int> Snap(Vessel v, string name)
    {
        if (_shots == null || v == null) yield break;
        _game.Survivor.PlaceAboard(v, new N.Vector3(5.6f, 0.55f, 0.9f) * v.Structure.Grid.CellSize);
        foreach (int x in _drive.LookAt(v.ToWorld(new N.Vector3(2.2f, 2f, 3.6f) * v.Structure.Grid.CellSize), 40)) yield return x;
        yield return 0;
        GetViewport().GetTexture().GetImage().SavePng($"{_shots}/{name}.png");
    }

    // ---- Put away and brought back ----------------------------------------------------------------

    /// <summary>
    /// A field stays with its structure when its world is put away and entered again: a room with one across its opening, kept by its
    /// record and put back (the ledger's path for a world out of play), has the same field there, up, as strong as it was and holding the air.
    /// Its deco pieces stay too, each where it stood, turned and painted as it was.
    /// </summary>
    IEnumerable<int> Kept(Vector3 spot)
    {
        var world = _game.Zone;
        FieldRig rig = FieldRig.Build(_game, spot);
        Vessel v = rig.Room;
        var tier = world.Data.Rules.ForceFields.TierOf("force-field-t2");
        ForceField f = SetDown(v, "force-field-t2", tier.Strength); // STAGING: set down whole
        for (int i = 0; i < 600 && !(f.Holding && rig.Sealed()); i++) yield return 0;
        bool before = f.Holding && rig.Sealed();
        _game.Fields.TimeScale = 0f; // STAGING: no regrowth, so what it was left at is what it must come back at
        ForceFields.Hit(v, f, tier.Strength * 0.4f);
        float left = f.Strength;
        Dress(v);
        var stood = v.Decos.ToList();
        foreach (int x in Snap(v, "1-before")) yield return x;

        ZoneLedger.Placing kept = WorldManager.PlacingOf(v, world);
        List<DecoPlaced> was = stood.Select(Still).ToList();
        world.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
        Vessel back = WorldManager.PutBack(world, Slice.Game.Seeds.Record(kept.Id), kept, new Bill());
        for (int i = 0; i < 600 && back != null && !(back.Powered && back.Structure.Fields.All(k => k.Holding) && Inside(back)); i++) yield return 0;
        ForceField again = back?.Structure.Fields.SingleOrDefault();
        Check(before && again != null && (again.Min, again.Max, again.Axis, again.Tier) == (f.Min, f.Max, f.Axis, f.Tier) && again.Holding && Inside(back)
                && Mathf.Abs(again.Strength - left) < 1f && left < tier.Strength,
            $"a structure whose world is put away and entered again keeps its force field: the same one, up, as strong as it was left and holding the air "
            + $"({(before ? "it held before" : "NOT UP BEFORE")}; {(back == null ? "not put back" : $"{back.Structure.Fields.Count} fields, {(Inside(back) ? "sealed" : "LEAKS")}, strength {again?.Strength:F0} of {left:F0}")})");
        string undone = Undone(was, back);
        Check(was.Count == 3 && undone == "", $"and its deco pieces, on its floor, a wall and its ceiling, each where it stood, turned and painted as it was ({was.Count} pieces; {(undone == "" ? "the same" : undone)})");
        foreach (int x in Snap(back, "2-put-away-and-back")) yield return x;
        _game.Fields.TimeScale = 1f;
        foreach (DecoPlaced d in was) d.Node.Free();
        if (back != null) world.Remove(back);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>
    /// A room with a field, one of its emitters plated, saved as a blueprint: it costs the field's one component and the plates, no emitter
    /// block; set down whole in Creative the field stands and holds the air; and built by the projector in Survival it goes on whole for that cost.
    /// </summary>
    IEnumerable<int> Copied(Playthrough play, Vector3 spot)
    {
        const string Tier = "force-field-t2";
        var world = _game.Zone;
        var items = world.Data.Items;
        FieldRig rig = FieldRig.Build(_game, spot);
        ForceField f = SetDown(rig.Room, Tier, 100f); // STAGING: set down whole, and harmed: a design's is new
        Building.Plate(rig.S, f.Corner(1), rig.S.Catalogue.Type("forcefield-emitter-iron"));
        Dress(rig.Room);
        foreach (int x in Snap(rig.Room, "3-another-room")) yield return x;
        List<DecoPlaced> was = rig.Room.Decos.Select(Still).ToList();
        string text = BlueprintLibrary.Text(rig.S, "Field room");
        Structure plan = Blueprint.Load(text, rig.S.Catalogue, out List<string> errors);
        Check(plan != null && plan.Decos.Count == 3 && Blueprint.Save(plan) == text, $"a dressed room saved as a blueprint, loaded and saved again reads the same ({plan?.Decos.Count} deco pieces, {plan?.Fields.Count} fields, {text.Length} characters; {string.Join("; ", errors)})");
        Bill cost = plan == null ? new Bill() : BlueprintLibrary.Cost(items, plan), all = new();
        foreach (var (p, b) in rig.S.Blocks()) if (!rig.S.TypeOf(b).IsFieldEmitter) all.Add(BuildingBridge.ItemsOf(items, rig.S, b));
        all.Add(Tier, 1);
        all.Add(DecoCatalogue.UniversalItem, was.Count);
        all.Add("iron-plate", rig.S.Catalogue.PlatesOf(rig.S.Get(f.Corner(1))));
        Check(plan?.Fields.Count == 1 && cost.Equals(all),
            $"a blueprint of a room with a force field costs its blocks, the field's one component and the plates on its emitters, no emitter block, and a deco block for each deco piece ({items.Describe(cost, 12)}{string.Join("; ", errors)})");
        world.Remove(rig.Room);
        foreach (int x in _drive.Wait(5)) yield return x;
        if (plan == null) yield break;

        bool Same(Vessel v) => v != null && v.Structure.Fields.Count == 1 && v.Structure.Fields[0] is var k && (k.Min, k.Max, k.Axis, k.Tier) == (f.Min, f.Max, f.Axis, f.Tier)
                               && Enumerable.Range(0, 4).All(i => v.Structure.TryGet(f.Corner(i), out Block e) && plan.Get(f.Corner(i)) is var want && e.Type == want.Type && e.Rot == want.Rot);
        float cap = world.Data.Rules.ForceFields.TierOf(Tier).Strength;
        string State(Vessel v) => v == null ? "not built" : $"{v.Structure.Count} of {plan.Count} blocks, {v.Structure.Fields.Count} fields, {(Inside(v) ? "sealed" : "LEAKS")}, strength {v.Structure.Fields.FirstOrDefault()?.Strength:F0} of {cap:F0}";
        IEnumerable<int> Run(Vessel v)
        {
            v?.Storage.Add("biofuel", 40);
            for (int i = 0; i < 600 && v != null && !(v.PendingDecos == 0 && v.Structure.Fields.All(k => k.Holding) && Inside(v)); i++) yield return 0;
        }

        Vessel whole = null;
        string why = null, undone;
        foreach (int x in play.PlaceWhole(plan, (placed, refused) => (whole, why) = (placed, refused))) yield return x;
        foreach (int x in Run(whole)) yield return x;
        Check(Same(whole) && Inside(whole) && whole.Structure.Fields[0].Strength == cap, $"set down whole, its field stands over the same opening, new and at full strength, and holds the air ({State(whole)}{why})");
        undone = Undone(was, whole);
        Check(whole != null && undone == "", $"and its deco pieces stand where the blueprint has them, turned and painted the same ({(undone == "" ? "the same" : undone)})");
        foreach (int x in Snap(whole, "4-set-down-whole")) yield return x;
        if (whole != null) world.Remove(whole);
        foreach (int x in _drive.Wait(5)) yield return x;

        // By hand from the bag: the field's component short at first, and nothing of it goes on.
        var builder = _game.Builder;
        _game.Progress.AllOpen = true;
        foreach (var (id, n) in cost) if (_game.Pack[id] < n && id != Tier) _game.Pack.Add(id, n - _game.Pack[id]);
        while (_game.Pack[Tier] > 0) _game.Pack.Storage.Remove(Tier, _game.Pack[Tier]);
        Vector3 pad = play.FlatSpot(spot, 45f, span: 14f);
        Playthrough.Clearing(world, pad, 14f);
        _game.Survivor.PlaceOutside((world.Grounds.NaturalAt(pad.X, pad.Z - 7f) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled(20)) yield return x;
        foreach (int x in play.Tool(ToolMode.Gather)) yield return x; // (a block in hand would go down where the blueprint should)
        builder.Project(plan);
        for (int i = 0; i < 300 && !builder.PlanShown; i++) foreach (int x in _drive.LookAt(pad, 1)) yield return x;
        foreach (int x in _drive.Click()) yield return x;
        Vessel made = builder.Underway;
        // STAGING: the sleeper out of the room's own footprint, two cells back from it, as anyone told they are in the way steps.
        if (made != null)
        {
            var (low, high) = plan.Bounds();
            N.Vector3 at = made.Body.InParentToLocal(_game.Survivor.WorldFeet.ToNumerics());
            float clear = (low.Z - 2.5f) * plan.Grid.CellSize;
            if (at.Z > clear && at.Z < (high.Z + 2.5f) * plan.Grid.CellSize && at.X > (low.X - 2.5f) * plan.Grid.CellSize && at.X < (high.X + 2.5f) * plan.Grid.CellSize)
            {
                bool front = at.Z < (low.Z + high.Z) * 0.5f * plan.Grid.CellSize;
                Vector3 back = made.ToWorld(new N.Vector3(at.X, 0f, front ? clear : (high.Z + 2.5f) * plan.Grid.CellSize));
                _game.Survivor.PlaceOutside((world.Grounds.NaturalAt(back.X, back.Z) + Vector3.Up * 0.2f).ToNumerics());
                foreach (int x in _drive.UntilSettled(20)) yield return x;
            }
        }
        int left = 0;
        bool shy = false;
        string said = null;
        void Heard(string what, Color _) => said = what;
        builder.Said += Heard;
        var before = _game.Pack.Storage.Contents;
        for (int stalls = 0, given = 0; made != null && builder.Underway == made && stalls < 240;)
        {
            int count = made.Structure.Count;
            _drive.Face(made.Body.InParentPosition.ToGodot());
            _game.Controls.Primary = true;
            yield return 0;
            stalls = made.Structure.Count > count ? 0 : stalls + 1;
            if (stalls < 120 || given > 0) continue;
            // All but the field on: it waits for its component.
            (shy, left, given, stalls) = (made.Structure.Fields.Count == 0, plan.Count - made.Structure.Count, 1, 0);
            _game.Pack.Add(Tier, 1);
        }
        _game.Controls.Primary = false;
        builder.Said -= Heard;
        if (made != null && made.Structure.Count < plan.Count)
            GD.Print($"  (it stopped short of {string.Join(", ", plan.Blocks().Where(b => !made.Structure.Has(b.pos)).Take(6).Select(b => $"{plan.TypeOf(b.block).Id} at {b.pos}"))}: \"{said}\"; the sleeper at {(made.DrawTransform.AffineInverse() * _game.Survivor.Body.WorldPosition.ToGodot())} in it)");
        foreach (int x in Run(made)) yield return x;
        int plates = cost["iron-plate"], decos = before[DecoCatalogue.UniversalItem] - _game.Pack[DecoCatalogue.UniversalItem];
        Check(shy && left == 4 && Same(made) && made.Structure.Count == plan.Count && Inside(made) && _game.Pack[Tier] == 0 && before["iron-plate"] - _game.Pack["iron-plate"] == plates && plates > 0,
            $"built from the bag it waits for its field's component, then the field goes on whole with its four emitters for that one component and their plates "
            + $"({State(made)}; {left} blocks waiting, {(shy ? "no field" : "A FIELD")} without the component; {_game.Pack[Tier]} components left, {before["iron-plate"] - _game.Pack["iron-plate"]} of {plates} plates used; \"{builder.Verdict}\")");
        undone = Undone(was, made);
        Check(made != null && undone == "" && decos == was.Count, $"and once every block is on its deco pieces go up for a deco block each, where the blueprint has them ({decos} deco blocks used; {(undone == "" ? "the same" : undone)})");
        foreach (int x in Snap(made, "5-built-from-the-bag")) yield return x;
        foreach (DecoPlaced d in was) d.Node.Free();
        if (made != null) world.Remove(made);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>
    /// A piece thinner than its cells that belongs at a wall (a suit rack) stands with its back on the wall right behind it, on the wall's
    /// covering, and in the middle of its cells with none: when it is set, once its wall is gone, built or covered, and after its world was put away.
    /// Five on one deck, a piece and a turn of the dice's each: one keeps its wall, one loses it, one gets one, one's is covered, and one has a
    /// door for a wall, which is none, shut or open.
    /// </summary>
    IEnumerable<int> Backed(Vector3 spot)
    {
        const int Side = 6, Tall = 3;
        var world = _game.Zone;
        Catalogue cat = world.Data.Catalogue;
        var s = new Structure(cat) { Name = "Racks", Mode = CoreMode.Base };
        Block wall = Building.Make(s, cat.Type("iron-plated"));
        for (int x = 0; x < Side * 5; x++) for (int z = 0; z < Side; z++) s.Set(new Int3(x, 0, z), wall);
        s.SetCore(new Int3(0, 1, 0), Building.Make(s, cat.CoreType), GalHack.Claims.Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vessel v = Vessel.SpawnBase(world, s, (spot + Vector3.Up * 0.5f).ToNumerics(), 0f);
        float cell = s.Grid.CellSize;
        float Spare(DecoPiece p) => (p.Cells.Z * cell - p.Depth) * 0.5f;
        DecoPiece[] thin = Decor.Shared.Catalogue.Pieces.Where(p => Decor.Shared.Poi.Arrangements.BacksOnWall(p) && Spare(p) > 0.1f && p.Cells.Y <= Tall).ToArray();
        if (thin.Length == 0) throw new InvalidOperationException("SET-UP MISS: no piece that belongs at a wall is thinner than its cells");

        var sets = new List<(string What, DecoPiece Piece, Int3 Anchor, Int3 Back, List<Int3> Wall)>();
        foreach (string what in new[] { "keeps its wall", "loses its wall", "gets a wall", "has its wall covered", "has a door behind it" })
        {
            DecoPiece piece = thin[Rolled.Next(thin.Length)];
            int turns = Rolled.Next(4);
            var at = new Int3(sets.Count * Side + 2, 1, 2);
            var plan = v.PlanDeco(piece, at - Int3.UnitY, at, turns);
            if (plan.Why != null) throw new InvalidOperationException($"SET-UP MISS: no room for {piece.Id}: {plan.Why}");
            Vector3 b = plan.Local.Basis.Z.Round(); // (a piece's front is its -z)
            var back = new Int3((int)b.X, 0, (int)b.Z);
            // As high as the piece, behind all of it.
            List<Int3> behind = plan.Cells.Select(c => c + back).Where(c => !plan.Cells.Contains(c)).ToList();
            if (what == "has a door behind it")
                foreach (Int3 c in behind.Where(c => c.Y == 1)) Building.Place(s, c, Building.Make(s, cat.Type("door-plain-1x2x1"), null, Orientations.Find(new Mat3(new Int3(back.Z, 0, -back.X), Int3.UnitY, back))), GalHack.Claims.Claim.None);
            else if (what != "gets a wall") foreach (Int3 c in behind) s.Set(c, wall);
            sets.Add((what, piece, at, back, behind));
            v.ApplyEdits();
            plan = v.PlanDeco(piece, at - Int3.UnitY, at, turns);
            v.AddDeco(piece.Id, at, plan.Yaw, plan.Cells, plan.Local);
        }

        // How far each piece's back is from the face of the cell behind it, m, measured from where its node stands; and how far it should be.
        List<float> Gaps(Vessel of) => sets.Select(d =>
        {
            DecoPlaced on = of?.Decos.FirstOrDefault(o => o.Anchor == d.Anchor && o.Piece == d.Piece.Id);
            if (on == null) return float.NaN;
            var way = new Vector3(d.Back.X, 0, d.Back.Z);
            float face = d.Wall.Min(c => StructureBridge.CellCenter(of.Structure, c).ToGodot().Dot(way)) - cell * 0.5f;
            return face - on.Node.Transform.Origin.Dot(way) - d.Piece.Depth * 0.5f;
        }).ToList();
        string Said(List<float> gaps, float[] want) => string.Join(", ", sets.Select((d, i) => $"the {d.Piece.Id} that {d.What} {gaps[i]:F2} m of {want[i]:F2}"));
        bool At(List<float> gaps, float[] want) => gaps.Select((g, i) => Mathf.Abs(g - want[i]) < 0.005f).All(ok => ok);

        float[] first = { 0f, 0f, Spare(sets[2].Piece), 0f, Spare(sets[4].Piece) };
        List<float> set = Gaps(v);
        Check(At(set, first), $"a thin piece that belongs at a wall is set with its back on the wall behind it, and in the middle of its cells with none ({Said(set, first)})");

        foreach (Int3 c in sets[1].Wall) s.Clear(c);
        foreach (Int3 c in sets[2].Wall) s.Set(c, wall);
        Dir facing = Dirs.Closest(new N.Vector3(-sets[3].Back.X, 0, -sets[3].Back.Z));
        foreach (Int3 c in sets[3].Wall) if (!s.SetLining(c, facing, new Lining(LiningKind.Heavy))) throw new InvalidOperationException($"SET-UP MISS: the wall at {c} takes no covering");
        foreach (Int3 c in sets[4].Wall.Where(c => c.Y == 1)) if (!Building.Toggle(s, c)) throw new InvalidOperationException($"SET-UP MISS: the door at {c} doesn't open");
        v.ApplyEdits();
        float[] then = { 0f, Spare(sets[1].Piece), 0f, Lining.Out * cell, Spare(sets[4].Piece) };
        List<float> now = Gaps(v);
        Check(At(now, then), $"and once its wall is gone, built or covered, or the door behind it opens, it stands where that puts it ({Said(now, then)})");

        ZoneLedger.Placing kept = WorldManager.PlacingOf(v, world);
        world.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
        Vessel back2 = WorldManager.PutBack(world, Slice.Game.Seeds.Record(kept.Id), kept, new Bill());
        for (int i = 0; i < 600 && back2 != null && back2.PendingDecos > 0; i++) yield return 0;
        List<float> after = Gaps(back2);
        Check(At(after, now.ToArray()), $"and after its world was put away and entered again it stands in the same place as before ({Said(after, now.ToArray())})");
        if (back2 != null) world.Remove(back2);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>How a piece stands now, kept past the piece itself: its node a bare one, with its place alone.</summary>
    static DecoPlaced Still(DecoPlaced d)
    {
        var still = new DecoPlaced { Piece = d.Piece, Anchor = d.Anchor, Yaw = d.Yaw, Cells = d.Cells.ToList(), Node = new DecoNode { Transform = d.Node.Transform } };
        d.Coats.CopyTo(still.Coats, 0);
        return still;
    }

    /// <summary>A field across the rig's opening, its emitters bare, on a rig's room.</summary>
    static ForceField SetDown(Vessel v, string tier, float strength)
    {
        Structure s = v.Structure;
        var f = new ForceField(FieldRig.OpeningMin, FieldRig.OpeningMax, 2, tier) { Strength = strength };
        for (int i = 0; i < 4; i++) Building.Place(s, f.Corner(i), Building.Make(s, ForceFields.Emitter(s.Catalogue), null, f.CornerRot(i)), GalHack.Claims.Claim.None);
        s.Fields.Add(f);
        v.ApplyEdits();
        return f;
    }

    /// <summary>Is a rig's room sealed, on whatever structure it is now?</summary>
    static bool Inside(Vessel v) => v.Rooms.Sealed.Any(r => r.Cells.Contains(FieldRig.Inside));
}
