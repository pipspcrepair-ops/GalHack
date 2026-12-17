using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using Godot;
using Slice.Game;
using Slice.Tools;
using Slice.Ui;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Every picture in the item lists is there and is of what its object looks like now (root-fix-tasks.md, T4.10): no item, deco piece, armour
/// shape or styled block without one, none drawn from a look since changed, none of nothing. No world and no window: a few seconds. Looked
/// at in an order of the seed's, so nothing rests on what was loaded first.
/// </summary>
public partial class PicturesTest : Node
{
    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(5);
        Slice.Boot.ResourceMount.Mount();
        try { Run(); }
        catch (Exception e) { Fail($"scenario threw: {e}"); }
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    static void Run()
    {
        var studio = new PictureStudio();
        Picture[] wanted = studio.Wanted().ToArray();
        GalHack.Testing.Rolls.From(WorldChoice.Tested.Seed).Shuffle(wanted);
        List<PictureFault> faults = studio.Faults(wanted, out _);
        Check(wanted.Length > 0 && faults.Count == 0, $"every item, deco piece, shape and styled block has its picture, of how it looks now, and no picture is of nothing ({wanted.Length} pictures){Said(faults.Select(f => $"{f.Name} {f.Why}").ToList())}");
        ItemIcons icons = ItemIcons.Shared;
        List<string> none = GameData.Shared.Items.Items.Where(i => icons.Get(i) == null).Select(i => i.Id).ToList();
        Check(none.Count == 0, $"every item's picture loads{Said(none)}");
    }

    static string Said(List<string> wrong) =>
        wrong.Count == 0 ? "" : $": {wrong.Count} wrong, run {PictureStudio.Command} and commit what it changes: {string.Join("; ", wrong.Take(12))}{(wrong.Count > 12 ? "; ..." : "")}";
}
