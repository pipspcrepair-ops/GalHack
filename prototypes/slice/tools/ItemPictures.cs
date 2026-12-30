using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Slice.Ui;

namespace Slice.Tools;

/// <summary>
/// Brings the item lists' pictures (data/pictures) up to date: draws those missing or drawn from a look their object no longer has, takes
/// out those of nothing, and writes down what each was drawn from. Run by tools\\item-pictures.ps1; -- --all draws every one again.
/// </summary>
public partial class ItemPictures : Node
{
    /// <summary>Drawn at once, and the frames each is given before it is read back.</summary>
    const int AtOnce = 32, Frames = 3;

    IEnumerator<int> _run;

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(15);
        if (DisplayServer.GetName() == "headless") throw new InvalidOperationException("pictures are drawn in a window");
        Engine.TimeScale = 0; // whatever moves or pulses is drawn at rest, the same every time
        Slice.Boot.ResourceMount.Mount();
        _run = Draw().GetEnumerator();
    }

    public override void _Process(double delta)
    {
        bool more;
        int code = 0;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            GD.PrintErr($"item pictures: {e}");
            (more, code) = (false, 1);
        }
        if (more) return;
        SetProcess(false);
        Wildlife.Shutdown.Quit(this, code);
    }

    IEnumerable<int> Draw()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var studio = new PictureStudio();
        List<Picture> wanted = studio.Wanted();
        List<PictureFault> faults = studio.Faults(wanted, out Dictionary<string, PicturePrint> now, drawing: true);
        foreach (PictureFault left in faults.Where(f => f.Draw == null)) File.Delete(PathOf(left.Name));
        var waiting = new Queue<Picture>(OS.GetCmdlineUserArgs().Contains("--all") ? wanted : faults.Where(f => f.Draw != null).Select(f => f.Draw));
        int drew = waiting.Count;
        var views = new List<(Picture Of, SubViewport View, int Frames)>();
        while (waiting.Count > 0 || views.Count > 0)
        {
            for (int i = views.Count - 1; i >= 0; i--)
            {
                var (of, view, frames) = views[i];
                if (frames < Frames) { views[i] = (of, view, frames + 1); continue; }
                Image image = view.GetTexture().GetImage();
                if (image.GetUsedRect().Size == Vector2I.Zero) throw new InvalidOperationException($"{of.Name} draws nothing");
                if (image.GetWidth() != ItemIcons.Size) image.Resize(ItemIcons.Size, ItemIcons.Size, Image.Interpolation.Lanczos); // (drawn finer than it is kept)
                string path = PathOf(of.Name);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                if (image.SavePng(path) != Error.Ok) throw new IOException($"can't write {path}");
                view.QueueFree();
                views.RemoveAt(i);
            }
            while (waiting.Count > 0 && views.Count < AtOnce)
            {
                Picture p = waiting.Dequeue();
                SubViewport view = p.SetUp();
                AddChild(view);
                views.Add((p, view, 0));
            }
            yield return 0;
        }
        PictureStudio.Write(now);
        GD.Print($"item pictures: {wanted.Count} wanted, {drew} drawn, {faults.Count(f => f.Draw == null)} taken out, {clock.Elapsed.TotalSeconds:F1} s");
    }

    static string PathOf(string name) => Path.Combine(ItemIcons.Folder, name + ".png");
}
