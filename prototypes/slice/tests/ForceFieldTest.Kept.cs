using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Orbit;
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
