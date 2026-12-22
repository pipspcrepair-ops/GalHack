using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using Godot;
using Slice.Items;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using FieldRules = Slice.Game.SliceRules.FieldRules;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>The emitter styles (T7.34): each picked on the tile table and drawn by the sleeper's hands across the field room's opening, on a base and on a landed ship.</summary>
public partial class ForceFieldTest
{
    IEnumerable<int> Styles(Playthrough play, string component, FieldRules rules, Vessel used)
    {
        var pack = _game.Pack;
        var builder = _game.Builder;
        BlockType emitter = ForceFields.Emitter(used.Structure.Catalogue);
        var dark = emitter.Styles.Where(l => !Unbroken(ForceFields.Lit(l))).Select(l => l.StyleName).ToList();
        Check(dark.Count == 0, $"each emitter style is lit along its sides to the field from one arm's end to the other's, unbroken ({string.Join(", ", emitter.Styles.Select(l => $"{l.StyleName} {ForceFields.Lit(l).Count}"))}; broken: {string.Join(", ", dark)})");

        pack.Add(component, 2 * emitter.StyleCount + 1); // (all it takes at once: a stack used up and added again lands in another slot)
        int slot = Enumerable.Range(0, PlayerInventory.ToolbarSlots).FirstOrDefault(i => pack.Grid[i].Item == component, -1);
        if (slot < 0)
        {
            slot = 2;
            foreach (int x in play.ToToolbar(component, slot)) yield return x;
            foreach (int x in play.CloseMenu()) yield return x;
        }
        foreach (int x in play.Select(slot)) yield return x;
        BlockType table = builder.TableFor(pack.Hand, pack.HandItem);
        var keys = table == null ? new List<string>() : builder.Pages(table).SelectMany(p => p.Tiles).Select(t => t.Id).ToList();
        Check(table == emitter && keys.Count == emitter.StyleCount && keys.Count >= 3, $"a force field component in hand, the tile table shows its emitter styles ({string.Join(", ", keys)})");

        var placed = new List<string>();
        var held = new List<string>();
        int tried = 0, overdrawn = 0;
        var over = new List<string>();
        foreach (bool ship in new[] { false, true })
        {
            FieldRig rig = FieldRig.Build(_game, play.FlatSpot(_game.Start, ship ? 60f : 45f, span: 12f), ship);
            Vessel v = rig.Room;
            Structure s = v.Structure;
            foreach (int x in _drive.Wait(60)) yield return x;
            bool open = v.Powered && !rig.Sealed();
            for (int style = 0; style < emitter.StyleCount; style++)
            {
                string what = $"{emitter.Styles[style].StyleName} on a {(ship ? "ship" : "base")}";
                builder.Pick(emitter, Catalogue.StyledKey(emitter, style));
                StandOutside(rig);
                foreach (int x in _drive.Wait(20)) yield return x;
                Vector3 from = rig.World(1.5f, 1f, 0f), to = rig.World(5f, 3f, 0f);
                foreach (int x in _drive.LookAt(from, 8)) yield return x;
                _game.Controls.PrimaryPressed = _game.Controls.Primary = true;
                _drive.Face(from);
                yield return 0;
                for (int i = 0; i < 16; i++)
                {
                    _game.Controls.Primary = true;
                    _drive.Face(to);
                    yield return 0;
                }
                string said = builder.Verdict;
                _game.Controls.Primary = false;
                foreach (int x in _drive.Wait(6)) yield return x;
                ForceField f = s.Fields.SingleOrDefault();
                BlockType[] stand = f == null ? Array.Empty<BlockType>() : Enumerable.Range(0, 4).Select(i => s.TryGet(f.Corner(i), out Block b) ? s.LookOf(b) : null).ToArray();
                if (f == null || f.Tiles != 12 || stand.Any(l => l != emitter.Styles[style]))
                {
                    placed.Add($"{what}: {f?.Tiles ?? 0} tiles, {string.Join("/", stand.Select(l => l?.StyleName ?? "none"))}, \"{said}\"");
                    if (f == null) continue;
                }
                tried++;
                bool up = f.Holding && rig.Sealed();
                // Another drawn over it, clear of its emitters, so only the fields meet: on its own plane from outside, and lying across it from
                // within. Red, and let go, nothing placed or used (owner, 22 Dec: "we shouldn't be able to overlap fields").
                foreach (bool across in new[] { false, true })
                {
                    if (across) _game.Survivor.PlaceAboard(v, rig.Local(3.5f, 0.55f, 1.3f)); else StandOutside(rig);
                    foreach (int x in _drive.Wait(20)) yield return x;
                    Vector3 press = rig.World(3f, 0.5f, 0.1f), far = across ? rig.World(4f, 1f, 1f) : rig.World(4f, 3f, 0f);
                    foreach (int x in _drive.LookAt(press, 8)) yield return x;
                    Int3 first = builder.PlaceCell;
                    int had = pack[component], fields = builder.FieldsPlaced;
                    _game.Controls.PrimaryPressed = _game.Controls.Primary = true;
                    _drive.Face(press);
                    yield return 0;
                    for (int i = 0; i < 16; i++)
                    {
                        _game.Controls.Primary = true;
                        _drive.Face(far);
                        yield return 0;
                    }
                    bool red = builder.Drawing && !builder.DrawnCanGo && builder.Verdict.Contains("OCCUPIED");
                    string why = builder.Verdict;
                    _game.Controls.Primary = false;
                    foreach (int x in _drive.Wait(6)) yield return x;
                    overdrawn++;
                    if (first != new Int3(3, 1, 0) || !red || s.Fields.Count != 1 || builder.FieldsPlaced != fields || pack[component] != had || !f.Holding)
                        over.Add($"{what}, {(across ? "across" : "on its plane")}: from {first}, {(red ? "red" : "NOT RED")} \"{why}\", {s.Fields.Count} fields, {had} to {pack[component]} in the stack");
                }
                ForceFields.Hit(v, f, f.Strength + 100f);
                foreach (int x in _drive.Wait(3)) yield return x;
                bool down = !f.Holding && !rig.Sealed();
                if (!open || !up || !down) held.Add($"{what}: open {(open ? "leaks" : "SEALED OR UNPOWERED")}, up {(up ? "sealed" : "LEAKS")}, down {(down ? "leaks" : "SEALED")}");
                // STAGING: taken away for the next.
                for (int i = 0; i < 4; i++) Building.Remove(s, f.Corner(i), null);
                s.Fields.Remove(f);
                s.AirChanged();
                v.ApplyEdits();
                foreach (int x in _drive.Wait(3)) yield return x;
            }
        }
        builder.Pick(emitter, emitter.Id);
        Check(over.Count == 0 && overdrawn == 4 * emitter.StyleCount, $"a field drawn over another, on its plane or across it, is red and places nothing, in every emitter style, on a base and on a ship ({overdrawn} drawn; {string.Join("; ", over)})");
        Check(placed.Count == 0, $"every emitter style, picked and drawn by hand, stands in all four corners of its field, on a base and on a ship ({emitter.StyleCount} styles; {string.Join("; ", placed)})");
        Check(held.Count == 0 && tried == 2 * emitter.StyleCount, $"with every style the field holds the room's air while it is up and lets it out while it is down, on a base and on a ship ({tried} tried; {string.Join("; ", held)})");
    }

    /// <summary>Whether a style's lit sides follow on from the end of one arm, at the cell's far x edge, to the end of the other, at its far y edge.</summary>
    static bool Unbroken(List<(N.Vector3 From, N.Vector3 To, N.Vector3 Away)> lit)
    {
        const float Near = 2e-3f;
        var left = lit.ToList();
        N.Vector3? end = null;
        while (left.Count > 0)
        {
            int k = left.FindIndex(l => end is { } e ? N.Vector3.Distance(l.From, e) < Near : MathF.Abs(l.From.X - 0.5f) < Near);
            if (k < 0) return false;
            end = left[k].To;
            left.RemoveAt(k);
        }
        return end is { } last && MathF.Abs(last.Y - 0.5f) < Near;
    }
}
