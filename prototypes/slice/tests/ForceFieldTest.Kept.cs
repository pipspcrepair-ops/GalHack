using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Construction;
using Slice.Game;
using Slice.Orbit;
using Slice.Player;
using Slice.Vessels;
using Slice.Worlds;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

public partial class ForceFieldTest
{
    /// <summary>
    /// A field stays with its structure when its world is put away and entered again: a room with one across its opening, kept by its
    /// record and put back (the ledger's path for a world out of play), has the same field there, up, as strong as it was and holding the air.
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

        ZoneLedger.Placing kept = WorldManager.PlacingOf(v, world);
        Bill held = v.Storage.Contents;
        world.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
        Vessel back = _game.Worlds.PutBack(world, Slice.Game.Seeds.Record(kept.Id), kept, held);
        for (int i = 0; i < 600 && back != null && !(back.Powered && back.Structure.Fields.All(k => k.Holding) && Inside(back)); i++) yield return 0;
        ForceField again = back?.Structure.Fields.SingleOrDefault();
        Check(before && again != null && (again.Min, again.Max, again.Axis, again.Tier) == (f.Min, f.Max, f.Axis, f.Tier) && again.Holding && Inside(back)
                && Mathf.Abs(again.Strength - left) < 1f && left < tier.Strength,
            $"a structure whose world is put away and entered again keeps its force field: the same one, up, as strong as it was left and holding the air "
            + $"({(before ? "it held before" : "NOT UP BEFORE")}; {(back == null ? "not put back" : $"{back.Structure.Fields.Count} fields, {(Inside(back) ? "sealed" : "LEAKS")}, strength {again?.Strength:F0} of {left:F0}")})");
        _game.Fields.TimeScale = 1f;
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
        Structure plan = Blueprint.Load(BlueprintLibrary.Text(rig.S, "Field room"), rig.S.Catalogue, out List<string> errors);
        Bill cost = plan == null ? new Bill() : BlueprintLibrary.Cost(items, plan), all = new();
        foreach (var (p, b) in rig.S.Blocks()) if (!rig.S.TypeOf(b).IsFieldEmitter) all.Add(BuildingBridge.ItemsOf(items, rig.S, b));
        all.Add(Tier, 1);
        all.Add("iron-plate", rig.S.Catalogue.PlatesOf(rig.S.Get(f.Corner(1))));
        Check(plan?.Fields.Count == 1 && cost.Equals(all),
            $"a blueprint of a room with a force field costs its blocks, the field's one component and the plates on its emitters, no emitter block ({items.Describe(cost, 12)}{string.Join("; ", errors)})");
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
            for (int i = 0; i < 600 && v != null && !(v.Structure.Fields.All(k => k.Holding) && Inside(v)); i++) yield return 0;
        }

        Vessel whole = null;
        string why = null;
        foreach (int x in play.PlaceWhole(plan, (placed, refused) => (whole, why) = (placed, refused))) yield return x;
        foreach (int x in Run(whole)) yield return x;
        Check(Same(whole) && Inside(whole) && whole.Structure.Fields[0].Strength == cap, $"set down whole, its field stands over the same opening, new and at full strength, and holds the air ({State(whole)}{why})");
        if (whole != null) world.Remove(whole);
        foreach (int x in _drive.Wait(5)) yield return x;

        // By hand from the bag: the field's component short at first, and nothing of it goes on.
        var builder = _game.Builder;
        _game.Progress.AllOpen = true;
        foreach (var (id, n) in cost) if (_game.Pack[id] < n && id != Tier) _game.Pack.Add(id, n - _game.Pack[id]);
        while (_game.Pack[Tier] > 0) _game.Pack.Storage.Remove(Tier, _game.Pack[Tier]);
        Vector3 pad = play.FlatSpot(spot, 45f, span: 14f);
        Playthrough.Clearing(world, pad, 14f);
        _game.Survivor.PlaceOutside((world.Grounds.NaturalAt(pad.X, pad.Z - 12f) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled(20)) yield return x;
        foreach (int x in play.Tool(ToolMode.Gather)) yield return x; // (a block in hand would go down where the blueprint should)
        builder.Project(plan);
        for (int i = 0; i < 300 && !builder.PlanShown; i++) foreach (int x in _drive.LookAt(pad, 1)) yield return x;
        foreach (int x in _drive.Click()) yield return x;
        Vessel made = builder.Underway;
        int left = 0;
        bool shy = false;
        var before = _game.Pack.Storage.Contents;
        for (int stalls = 0, given = 0; made != null && builder.Underway == made && stalls < 240;)
        {
            int count = made.Structure.Count;
            _drive.Face(made.Body.Position.ToGodot());
            _game.Controls.Primary = true;
            yield return 0;
            stalls = made.Structure.Count > count ? 0 : stalls + 1;
            if (stalls < 120 || given > 0) continue;
            // All but the field on: it waits for its component.
            (shy, left, given, stalls) = (made.Structure.Fields.Count == 0, plan.Count - made.Structure.Count, 1, 0);
            _game.Pack.Add(Tier, 1);
        }
        _game.Controls.Primary = false;
        foreach (int x in Run(made)) yield return x;
        int plates = cost["iron-plate"];
        Check(shy && left == 4 && Same(made) && made.Structure.Count == plan.Count && Inside(made) && _game.Pack[Tier] == 0 && before["iron-plate"] - _game.Pack["iron-plate"] == plates && plates > 0,
            $"built from the bag it waits for its field's component, then the field goes on whole with its four emitters for that one component and their plates "
            + $"({State(made)}; {left} blocks waiting, {(shy ? "no field" : "A FIELD")} without the component; {_game.Pack[Tier]} components left, {before["iron-plate"] - _game.Pack["iron-plate"]} of {plates} plates used; \"{builder.Verdict}\")");
        if (made != null) world.Remove(made);
        foreach (int x in _drive.Wait(5)) yield return x;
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
