using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using S = GalHack.Structures;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// A block's settings are its record's (F8, a severed section keeps every block's settings): lights given each their own colour, second
/// colour, animation, speed and seed keep them, field by field, on a section cut away and on the part it was cut from; through its
/// structure kept by its record and put back; and through a blueprint of it placed again, which carries none of its blocks' identity (a
/// pod's ID, a locker's owner and contents). A light taken down or replaced loses its settings; one switched in place keeps them.
/// </summary>
public partial class RespawnTest
{
    IEnumerable<int> Settings()
    {
        GD.Print("-- a block's settings ride on its record: lights cut away, kept and put back, copied --");
        SurfaceZone world = _game.Zone;
        S.Catalogue cat = world.Data.Catalogue;
        S.BlockType lamp = cat.Type("light");
        // Each light its own settings, drawn fresh: every animation, two colours apiece (a fade shows its second), a speed and a seed.
        uint[] colours = S.LightSettings.Palette.OrderBy(_ => Rolled.Next()).ToArray();
        S.LightAnim[] anims = Enum.GetValues<S.LightAnim>().OrderBy(_ => Rolled.Next()).ToArray();
        int n = 0;
        S.LightSettings Next() => S.LightSettings.Make(colours[n % colours.Length], anims[n % anims.Length], S.LightSettings.Speeds[Rolled.Next(3)], Rolled.Next(128), colours[(colours.Length - 1 - n++) % colours.Length],
            Rolled.Next(S.LightSettings.Levels.Length) - S.LightSettings.Middle);

        // Cut away: lights on an island held by one spar and on the base it hangs off; the spar shot away, each part keeps its own.
        Vector3 at = _play.FlatSpot(_game.Start, 70f, Rolled.Next(6), span: 16f);
        GD.Print($"  (set-up: {Playthrough.Clearing(world, at, 8f)} trees and boulders felled round the island's base)");
        Vessel isle = Base(at, island: true);
        foreach (int x in StandAt(_game, at + new Vector3(-6f, 0f, 6f))) yield return x;
        var onIsland = new[] { new S.Int3(-2, 3, 0), new S.Int3(0, 3, 2), new S.Int3(-1, 3, 1) }.ToDictionary(c => c, _ => Next());
        var onBase = new[] { new S.Int3(1, 1, -1), new S.Int3(2, 1, 2), new S.Int3(0, 1, -1) }.ToDictionary(c => c, _ => Next());
        string whyLit = Lit(isle, onIsland.Concat(onBase), lamp);
        foreach (int x in Ticks(5)) yield return x;
        var before = world.Vessels.ToHashSet();
        N.Vector3 hitAt = isle.Body.InParentPoint(StructureBridge.CellCenter(isle.Structure, Spar) - N.Vector3.UnitZ * 0.5f);
        isle.Hits.Shot(Spar, hitAt, GalHack.Physics.MathX.Rotate(isle.Body.InParentRotation, -N.Vector3.UnitZ), 1e6f, S.DamageType.Kinetic);
        foreach (int x in Ticks(120)) yield return x;
        Vessel cut = world.Vessels.FirstOrDefault(o => !before.Contains(o) && onIsland.Keys.Any(c => o.Structure.TryGet(c, out S.Block b) && o.Structure.TypeOf(b).IsLight));
        string cutOff = cut == null ? "no section holds them" : Unlike(cut.Structure, onIsland);
        string stayed = Unlike(isle.Structure, onBase);
        bool leftNone = onIsland.Keys.All(c => !isle.Structure.Has(c) && isle.Structure.RecordAt(c) == default);
        Check(whyLit == null && cut != null && cutOff == null && stayed == null && leftNone,
            $"a section cut away keeps its lights' settings, field by field, and the part it was cut from keeps its own ({whyLit ?? "lit"}; cut away: {cutOff ?? "all the same"}; the base: {stayed ?? "all the same"}; {(leftNone ? "nothing left behind" : "settings left on the base where the island stood")})");

        // A base with lights, a pod (an ID) and B's locker holding things (an owner and contents).
        Vector3 spot = _play.FlatSpot(_game.Start, 45f, Rolled.Next(6), span: 10f);
        Vessel v = Base(spot);
        foreach (int x in StandAt(_game, spot + new Vector3(5f, 0f, 5f))) yield return x;
        var lights = new[] { new S.Int3(-1, 1, -1), new S.Int3(1, 1, 1), new S.Int3(2, 1, 2) }.ToDictionary(c => c, _ => Next());
        string why = Lit(v, lights, lamp);
        var podCell = new S.Int3(2, 1, -2);
        S.Block pod = S.Building.Make(v.Structure, cat.Type("cryopod"));
        why ??= _game.Builder.Restore(v, podCell, pod, v.Structure.MaxHp(pod));
        var lockerCell = new S.Int3(1, 1, -1);
        S.Block locker = S.Building.Make(v.Structure, cat.Type("locker"));
        why ??= _game.Builder.Restore(v, lockerCell, locker, v.Structure.MaxHp(locker));
        foreach (int x in Ticks(5)) yield return x;
        var things = new Bill().Add("iron-bar", 5);
        v.Hold(lockerCell)?.Storage.AddAll(things);
        v.Own(lockerCell, _b.Id);
        ulong podId = v.Structure.RecordAt(podCell).Id;

        // A blueprint of it (BLUEPRINTS' save, a design) placed again by A: its lights' settings come with it, none of its blocks' identity.
        foreach (int x in StandAt(_game, _play.FlatSpot(_game.Start, 220f, Rolled.Next(6), span: 10f))) yield return x;
        string text = Slice.Construction.BlueprintLibrary.Text(v.Structure, "Lit base copy");
        S.Structure plan = S.Blueprint.Load(text, cat, out List<string> errors);
        Vessel copy = null;
        string whyCopy = plan == null ? string.Join("; ", errors) : null;
        if (plan != null) foreach (int x in _play.PlaceWhole(plan, (placed, refused) => (copy, whyCopy) = (placed, refused))) yield return x;
        foreach (int x in Ticks(5)) yield return x;
        string copied = copy == null ? $"not placed: {whyCopy}" : Unlike(copy.Structure, lights);
        bool names = text.Split('\n').Any(l => l.StartsWith("block ") && (l.Contains(" id=") || l.Contains(" owner="))), told = plan != null && plan.RecordAt(lockerCell).Held is { } said && new Bill(said).Equals(things);
        ulong copyPod = copy?.Structure.RecordAt(podCell).Id ?? 0;
        Check(why == null && podId != 0 && copy != null && copied == null && !names && told && copyPod != podId && copy.OwnerOf(lockerCell) == A.Id && copy.Hold(lockerCell)?.Storage.IsEmpty == true,
            $"a blueprint of it placed again: every light's settings come with it, field by field, and none of its blocks' identity (new pod ID, the locker the placer's and empty) ({why ?? "built"}; lights: {copied ?? "all the same"}; the blueprint {(names ? "NAMES AN ID OR OWNER" : "names no ID or owner")} and {(told ? "says what the locker held" : "DOESN'T SAY WHAT THE LOCKER HELD")}; pod {podId:x} -> {copyPod:x}; locker {(copy == null ? "none" : $"owner {Owner(copy.OwnerOf(lockerCell))}, holding {Items(copy.Hold(lockerCell)?.Storage.Contents)}")})");
        if (copy != null) world.Remove(copy);

        // Kept by its record and put back (the ledger's path): every light keeps its settings.
        foreach (int x in StandAt(_game, spot + new Vector3(6f, 0f, 6f))) yield return x;
        Slice.Orbit.ZoneLedger.Placing kept = Slice.Worlds.WorldManager.PlacingOf(v, world);
        string record = Slice.Game.Seeds.Record(v.Id);
        Bill rest = _game.Worlds.Holders().First(h => h.Id == record).Rest;
        world.Remove(v);
        foreach (int x in Ticks(5)) yield return x;
        Vessel back = Slice.Worlds.WorldManager.PutBack(world, record, kept, rest);
        foreach (int x in Ticks(10)) yield return x;
        string putBack = back == null ? "not put back" : Unlike(back.Structure, lights);
        Check(back != null && putBack == null,
            $"its structure kept by its record and put back, every light keeps its settings, field by field ({putBack ?? "all the same"})");
        if (back == null) yield break;

        // Taken down, or replaced, a light's settings go with it; switched off in place, it keeps them.
        S.Int3[] cells = lights.Keys.ToArray();
        S.Block lit = S.Building.Make(back.Structure, lamp, null, Floor);
        _game.Builder.Remove(back, cells[0]);
        string whyAgain = _game.Builder.Restore(back, cells[0], lit, back.Structure.MaxHp(lit));
        back.Structure.Set(cells[1], S.Building.Make(back.Structure, cat.Type("iron-plated")));
        bool replaced = back.Structure.RecordAt(cells[1]) == default;
        back.Structure.Set(cells[1], lit);
        bool switched = back.ToggleLight(cells[2]);
        foreach (int x in Ticks(5)) yield return x;
        S.LightSettings steady = S.LightSettings.Steady(lamp.GlowColor);
        Check(whyAgain == null && back.Structure.LightAt(cells[0]) == steady && replaced && back.Structure.LightAt(cells[1]) == steady
                && switched && back.Structure.Get(cells[2]).Off && Unlike(back.Structure, new Dictionary<S.Int3, S.LightSettings> { [cells[2]] = lights[cells[2]] }) == null,
            $"a light taken down and built again, or replaced and put back, glows its own colour, steady; one switched off in place keeps its settings ({whyAgain ?? "built again"}: {Fields(steady, back.Structure.LightAt(cells[0])) ?? "steady"}; replaced: {(replaced ? "record gone" : "record kept")}, {Fields(steady, back.Structure.LightAt(cells[1])) ?? "steady"}; switched off: {Fields(lights[cells[2]], back.Structure.LightAt(cells[2])) ?? "the same"})");

        world.Remove(back);
        world.Remove(isle);
        if (cut != null) world.Remove(cut);
        foreach (int x in Ticks(5)) yield return x;
    }

    /// <summary>A turn that sets a light (it hangs by its back) on the floor beneath it.</summary>
    static int Floor => Enumerable.Range(0, 24).First(r => S.Orientations.ToWorld(r, S.Dir.PosZ) == S.Dir.NegY);

    /// <summary>Builds a light at each cell, through the build tool, and gives it its settings as the Core tab does. The first refusal, or null.</summary>
    string Lit(Vessel v, IEnumerable<KeyValuePair<S.Int3, S.LightSettings>> lights, S.BlockType lamp)
    {
        S.Block block = S.Building.Make(v.Structure, lamp, null, Floor);
        foreach (var (cell, set) in lights)
        {
            if (_game.Builder.Restore(v, cell, block, v.Structure.MaxHp(block)) is string why) return $"a light at {cell}: {why}";
            if (v.StyleLights(cell, _ => set) != 1) return $"the light at {cell} took no settings";
        }
        return null;
    }

    /// <summary>Each light that isn't as it was set, field by field; null when all are.</summary>
    static string Unlike(S.Structure s, IReadOnlyDictionary<S.Int3, S.LightSettings> want)
    {
        var off = want.Select(kv => (kv.Key, Why: !s.TryGet(kv.Key, out S.Block b) || !s.TypeOf(b).IsLight ? "no light" : Fields(kv.Value, s.LightAt(kv.Key))))
            .Where(x => x.Why != null).Select(x => $"{x.Key} {x.Why}").ToList();
        return off.Count == 0 ? null : string.Join("; ", off);
    }

    /// <summary>The fields of a light's settings that differ (wanted/got), or null.</summary>
    static string Fields(S.LightSettings want, S.LightSettings got)
    {
        var d = new List<string>();
        if (want.Color != got.Color) d.Add($"colour {want.Color:x6}/{got.Color:x6}");
        if (want.Color2 != got.Color2) d.Add($"second colour {want.Color2:x6}/{got.Color2:x6}");
        if (want.Anim != got.Anim) d.Add($"animation {want.Anim}/{got.Anim}");
        if (want.Speed != got.Speed) d.Add($"speed {want.Speed}/{got.Speed}");
        if (want.Seed != got.Seed) d.Add($"seed {want.Seed}/{got.Seed}");
        if (want.Step != got.Step) d.Add($"brightness {want.Level}/{got.Level}");
        return d.Count == 0 ? null : string.Join(", ", d);
    }
}
