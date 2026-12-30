using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Structures.Presentation;
using Godot;
using Slice.Game;
using Slice.Tools;
using Slice.Ui;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Every picture in the item lists is there and is of what its object looks like now (root-fix-tasks.md, T4.10): no item, deco piece, armour
/// shape or styled block without one, none drawn from a look since changed, none of nothing, none cut at its frame's edge. No world and no window: a few seconds. Looked
/// at in an order of the seed's, so nothing rests on what was loaded first. And a picture's print goes by the signs its faces show, not by
/// their numbers: one that joins the set leaves every other picture as it was, and a drawing that changes marks the pictures it is in (U1).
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
        OwnLooks(studio); // (first: without one, nothing after it can be drawn)
        Picture[] wanted = studio.Wanted().ToArray();
        GalHack.Testing.Rolls.From(WorldChoice.Tested.Seed).Shuffle(wanted);
        List<PictureFault> faults = studio.Faults(wanted, out _);
        Check(wanted.Length > 0 && faults.Count == 0, $"every item, deco piece, shape and styled block has its picture, of how it looks now, and no picture is of nothing ({wanted.Length} pictures){Said(faults.Select(f => $"{f.Name} {f.Why}").ToList())}");
        ItemIcons icons = ItemIcons.Shared;
        List<string> none = GameData.Shared.Items.Items.Where(i => icons.Get(i) == null).Select(i => i.Id).ToList();
        Check(none.Count == 0, $"every item's picture loads{Said(none)}");
        Whole();
        Moved(studio, wanted);
        Signs(wanted);
    }

    /// <summary>
    /// A piece of a look moved by a little is drawn again by the tool that draws the pictures: the first corners of a look's first mesh are moved by 2 mm, one
    /// picture at a time, less than two machines' sums may differ by (T7.34: display-flight's and display-ship's glass had moved, and they were passed over).
    /// </summary>
    static void Moved(PictureStudio studio, Picture[] wanted)
    {
        var missed = new List<string>();
        int small = 0;
        for (int i = 0; i < 40; i++)
        {
            Picture of = wanted[i * wanted.Length / 40];
            PicturePrint Now(Picture p) { studio.Faults(new[] { p }, out Dictionary<string, PicturePrint> now); return now[p.Name]; }
            bool shifted = false;
            PicturePrint was = PicturePrint.Parse(Now(of).ToString()), again = Now(of); // (as its file keeps it)
            PicturePrint moved = Now(of with { SetUp = () => { SubViewport view = of.SetUp(); shifted = Shift(view, 0.002f); return view; } });
            if (PictureStudio.Stale(was, again, drawing: true)) missed.Add($"{of.Name}, which counts as moved when it isn't");
            if (!shifted || !was.Matches(moved)) continue; // (nothing to move, or moved by more than that)
            small++;
            if (!PictureStudio.Stale(was, moved, drawing: true)) missed.Add(of.Name);
        }
        Check(small >= 10 && missed.Count == 0, $"a picture whose piece moved by a little is drawn again ({small} of 40 looked at moved by less than two machines may differ by){Said(missed)}");
    }

    /// <summary>Moves the first corners, a box's, of a look's first mesh of its own a little to their side.</summary>
    static bool Shift(Node n, float by)
    {
        if (n is MeshInstance3D { Mesh: ArrayMesh was } m && was.GetSurfaceCount() > 0)
        {
            var mesh = new ArrayMesh();
            for (int s = 0; s < was.GetSurfaceCount(); s++)
            {
                Godot.Collections.Array a = was.SurfaceGetArrays(s);
                if (s == 0)
                {
                    Vector3[] corners = a[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                    for (int i = 0; i < Math.Min(24, corners.Length); i++) corners[i].X += by;
                    a[(int)Mesh.ArrayType.Vertex] = corners;
                }
                mesh.AddSurfaceFromArrays(was.SurfaceGetPrimitiveType(s), a, flags: was.SurfaceGetFormat(s) & ~(Mesh.ArrayFormat)0x1FFF);
                mesh.SurfaceSetMaterial(s, was.SurfaceGetMaterial(s));
            }
            m.Mesh = mesh;
            return true;
        }
        foreach (Node c in n.GetChildren()) if (Shift(c, by)) return true;
        return false;
    }

    /// <summary>Every picture file holds its whole piece: nothing is drawn in the frame's outermost row or column, not even part of a dot.</summary>
    static void Whole()
    {
        var cut = new List<string>();
        List<((string Folder, string Id) Key, Image Image)> read = ItemIcons.Read();
        foreach (var (key, image) in read)
        {
            int last = image.GetWidth() - 1, on = 0;
            for (int i = 0; i <= last; i++)
                foreach (var (x, y) in new[] { (i, 0), (i, last), (0, i), (last, i) })
                    if (image.GetPixel(x, y).A8 > 0) on++;
            if (image.GetHeight() != last + 1 || on > 0) cut.Add($"{key.Folder}/{key.Id} ({on} dots)");
        }
        Check(read.Count > 0 && cut.Count == 0, $"every picture holds its whole piece, clear of the frame's edge ({read.Count} pictures){Said(cut.Order(StringComparer.Ordinal).ToList())}");
    }

    /// <summary>Every item with no model in play (materials, parts, food, medicine, ammunition, unique finds) is drawn as itself, by a look of its own.</summary>
    static void OwnLooks(PictureStudio studio)
    {
        ItemDef[] all = GameData.Shared.Items.Items.Where(i => !i.IsDecoPiece && studio.SourceOf(i) == PictureStudio.Source.StandIn).ToArray(); // (a deco piece is shown by its own model)
        var none = new List<string>();
        foreach (ItemDef item in all)
            try { studio.Render(item).Free(); }
            catch (KeyNotFoundException) { none.Add($"{item.Id} ({item.Category})"); }
        Check(all.Length > 0 && none.Count == 0, $"every item with no model in play has a look of its own to be drawn from ({string.Join(", ", all.GroupBy(i => i.Category).Select(g => $"{g.Count()} {g.Key}"))}){(none.Count == 0 ? "" : $": {string.Join(", ", none)} without")}");
    }

    static void Signs(Picture[] wanted)
    {
        PicturePrint.SignLists set = PicturePrint.SignLists.OfTheGame();
        var signed = new List<(string Name, SubViewport Look, HashSet<string> Shown)>();
        foreach (Picture p in wanted)
        {
            SubViewport look = p.SetUp();
            var shown = new HashSet<string>();
            Renumber(look, (stencil, n) =>
            {
                IReadOnlyList<string> names = stencil ? set.Stencils : set.Pictures;
                if (n < 0 || n >= names.Count) throw new InvalidOperationException($"{p.Name} shows {(stencil ? "stencil" : "sign")} {n}, and there are {names.Count} ({GalHack.Structures.Sign.Named.Length} signs now)");
                shown.Add((stencil ? "stencil " : "sign ") + names[n]); // (one name may be both)
                return n;
            });
            if (shown.Count > 0) signed.Add((p.Name, look, shown));
            else look.Free();
        }
        var game = new PicturePrint.Reader(set);
        Dictionary<string, PicturePrint> was = signed.ToDictionary(s => s.Name, s => game.Of(s.Look));

        // One of the signs shown is drawn anew: the pictures it is in are stale, and only they.
        Random rng = GalHack.Testing.Rolls.From(WorldChoice.Tested.Seed);
        Image other = Image.CreateEmpty(128, 128, true, Image.Format.R8);
        List<string> wrong;
        foreach (string kind in new[] { "stencil ", "sign " }) // (a mask printed on a block's face, a picture on a sign of its own)
        {
            string[] of = signed.SelectMany(s => s.Shown).Where(n => n.StartsWith(kind, StringComparison.Ordinal)).Distinct().Order(StringComparer.Ordinal).ToArray();
            GD.Print($"  ({of.Length} shown of kind {kind.Trim()}: {string.Join(", ", of)})");
            if (of.Length == 0) continue;
            string drawn = of[rng.Next(of.Length)];
            var redrawn = new PicturePrint.Reader(set with
            {
                Masks = set.Masks.Select((m, i) => "stencil " + set.Stencils[i] == drawn ? other : m).ToArray(),
                Drawing = name => "sign " + name == drawn ? other : set.Drawing(name),
            });
            wrong = signed.Where(s => redrawn.Of(s.Look).Matches(was[s.Name]) == s.Shown.Contains(drawn)).Select(s => s.Name).ToList();
            Check(wrong.Count == 0, $"a sign drawn anew makes the pictures it is in stale and no other ({drawn}, in {signed.Count(s => s.Shown.Contains(drawn))} of {signed.Count} pictures with signs){Said(wrong)}");
        }

        // A sign joins before all the rest, in both lists: every other's number moves up by one, and each picture is as it was.
        var joined = new PicturePrint.Reader(new(set.Stencils.Prepend("a_new_sign").ToArray(), set.Masks.Prepend(other).ToArray(), set.Pictures.Prepend("a_new_sign").ToArray(), name => name == "a_new_sign" ? other : set.Drawing(name)));
        foreach (var s in signed) Renumber(s.Look, (_, n) => n + 1);
        wrong = signed.Select(s => (s.Name, Now: joined.Of(s.Look))).Where(s => !s.Now.Matches(was[s.Name])).Select(s => $"{s.Name} ({was[s.Name]}, {s.Now} now)").ToList();
        Check(signed.Count > 0 && wrong.Count == 0, $"a sign that joins the set makes no picture of another stale, though every number moves ({signed.Count} pictures with signs){Said(wrong)}");
        foreach (var s in signed) s.Look.Free();
    }

    /// <summary>Gives every sign on a look's faces the number <paramref name="to"/> makes of its own (a stencil's place in the sheet, or else a picture's layer), its mesh made again of the same corners.</summary>
    static void Renumber(Node n, Func<bool, int, int> to)
    {
        foreach (Node c in n.GetChildren()) Renumber(c, to);
        if (n is not MeshInstance3D { Mesh: ArrayMesh now } shown) return;
        // (Always from the mesh as it was built: the engine stores a normal in steps, so one read back and stored twice may be a step off.)
        ArrayMesh mesh = AsBuilt.TryGetValue(shown, out ArrayMesh first) ? first : AsBuilt[shown] = now;
        var made = new ArrayMesh();
        bool any = false;
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            Godot.Collections.Array a = mesh.SurfaceGetArrays(s);
            if (PicturePrint.OfBlocks(mesh.SurfaceGetMaterial(s)) && a[(int)Mesh.ArrayType.TexUV2].VariantType == Variant.Type.PackedVector2Array)
            {
                Vector2[] paint = a[(int)Mesh.ArrayType.TexUV2].AsVector2Array();
                for (int i = 0; i < paint.Length; i++)
                {
                    (uint accent, int flags) = ((uint)paint[i].X, (int)paint[i].Y);
                    var (place, turn) = BlockMaterials.StencilOf(flags, accent);
                    if (place >= 0)
                    {
                        FaceLook look = BlockMaterials.Stencilled(new FaceLook(default, accent, flags), to(true, place), turn);
                        paint[i] = new Vector2(look.Accent, look.Flags);
                    }
                    else if ((flags & BlockMaterials.SignMark) == BlockMaterials.SignMark) paint[i] = new Vector2(to(false, (int)accent), flags);
                    else continue;
                    any = true;
                }
                a[(int)Mesh.ArrayType.TexUV2] = paint;
            }
            made.AddSurfaceFromArrays(mesh.SurfaceGetPrimitiveType(s), a, flags: mesh.SurfaceGetFormat(s));
            made.SurfaceSetMaterial(s, mesh.SurfaceGetMaterial(s));
        }
        if (any) shown.Mesh = made;
    }

    static readonly Dictionary<MeshInstance3D, ArrayMesh> AsBuilt = new();

    static string Said(List<string> wrong) =>
        wrong.Count == 0 ? "" : $": {wrong.Count} wrong, run {PictureStudio.Command} and commit what it changes: {string.Join("; ", wrong.Take(12))}{(wrong.Count > 12 ? "; ..." : "")}";
}
