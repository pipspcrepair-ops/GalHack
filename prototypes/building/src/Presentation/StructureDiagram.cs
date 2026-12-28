using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Godot;

namespace GalHack.Structures.Presentation;

/// <summary>
/// The diagram (<see cref="Diagram"/>) of one structure as its boards show it: one picture for all of them, drawn from its own blocks, dark until the first is ready.
/// Its chunks are read a few at a time on the frame, those changed since the last alone; what is drawn from them is worked out and painted on a worker, one at a time,
/// and no frame and no tick waits for it.
/// </summary>
public sealed class StructureDiagram : IDisposable
{
    /// <summary>What reading its chunks may take of a frame, ms; one always goes.</summary>
    const double BudgetMs = 0.25;

    readonly Structure _of;
    readonly Action<string, Exception> _fault;
    readonly Dictionary<Int3, DiagramPart> _parts = new();
    HashSet<Int3> _changed;
    readonly Queue<Int3> _reading = new();
    Int3[] _sheets = Array.Empty<Int3>();
    int _sheetsAt = -1;
    /// <summary>What was read differs from what is drawn.</summary>
    bool _differs;
    readonly Task _rehearsed;
    Task<Made> _making;
    ImageTexture _picture;
    readonly uint[] _points = new uint[Diagram.Width * Diagram.Height];

    sealed record Made(Diagram Drawn, Image Picture, double Ms);

    /// <summary>What the structure's boards are drawn with, by kind: each kind's own drawing, and the one picture in all of them.</summary>
    readonly Dictionary<Display, ShaderMaterial> _materials = new();

    /// <summary>What every board of a kind is drawn with, made with the first of the kind.</summary>
    public ShaderMaterial Material(Display kind)
    {
        if (_materials.TryGetValue(kind, out ShaderMaterial own)) return own;
        own = _materials[kind] = DisplayArt.Own(kind);
        if (_picture != null) Dress(own);
        return own;
    }

    /// <summary>Hands a kind's material the picture as it is now, and where in it the view from above lies.</summary>
    void Dress(ShaderMaterial of)
    {
        of.SetShaderParameter("views", _picture);
        var (x, y, w, h) = Shown?.AboveAt ?? default;
        of.SetShaderParameter("above", new Vector4(x, y, w, h));
    }

    /// <summary>What its boards show now; null while the first is being drawn.</summary>
    public Diagram Shown { get; private set; }

    /// <summary>The points last painted (tests): what its boards show while it is <see cref="UpToDate"/>.</summary>
    public ReadOnlySpan<uint> Painted => _points;

    /// <summary>The health of all its blocks, and what they have whole, as last read.</summary>
    public (double Hp, double MaxHp) Health { get; private set; }

    /// <summary>What it did since the start (tests): chunks read and the ms of the frames' that took, the worst frame's; pictures drawn, the workers' ms for them, and the frames' to show them, the worst.</summary>
    public (int Chunks, double ReadMs, double WorstReadMs, int Pictures, double WorkMs, double WorstWorkMs, double ShowMs, double WorstShowMs) Work { get; private set; }

    /// <summary>Everything that changed is on its boards.</summary>
    public bool UpToDate => Shown != null && _changed.Count == 0 && _reading.Count == 0 && !_differs && _making == null && _sheetsAt == _of.Version;

    public StructureDiagram(Structure of, Action<string, Exception> fault = null)
    {
        (_of, _fault) = (of, fault);
        _changed = new HashSet<Int3>(of.Chunks.Keys);
        Catalogue catalogue = of.Catalogue;
        _rehearsed = Task.Run(() => DiagramPart.Rehearse(catalogue));
    }

    /// <summary>Chunks of it whose blocks or whose health changed.</summary>
    public void Changed(IEnumerable<Int3> chunks) => _changed.UnionWith(chunks);

    /// <summary>A board of it is seen: what changed is drawn next, once the last is done. Asked a few times a second, and it is drawn no oftener.</summary>
    public void Refresh()
    {
        if (_making != null || _reading.Count > 0 || !_rehearsed.IsCompleted) return;
        if (_rehearsed.IsFaulted) { _fault?.Invoke("the reading of its diagram", _rehearsed.Exception); return; }
        if (_sheetsAt != _of.Version)
        {
            _sheetsAt = _of.Version;
            Int3[] sheets = _of.Fields.SelectMany(f => f.Cells()).ToArray();
            _differs |= !sheets.AsSpan().SequenceEqual(_sheets);
            _sheets = sheets;
        }
        foreach (Int3 c in _changed) _reading.Enqueue(c);
        _changed.Clear();
        if (_reading.Count == 0 && _differs) Make();
    }

    /// <summary>A frame of it: reads on, and shows what a worker has finished.</summary>
    public void Step()
    {
        if (_reading.Count > 0) Read();
        if (_making is not { IsCompleted: true } done) return;
        _making = null;
        if (done.IsFaulted) { _fault?.Invoke("the diagram of its boards", done.Exception); return; } // (they show it as it was till it next changes)
        long started = Stopwatch.GetTimestamp();
        var (drawn, picture, workMs) = done.Result;
        if (_picture == null) _picture = ImageTexture.CreateFromImage(picture); else _picture.Update(picture);
        picture.Dispose();
        Shown = drawn;
        foreach (ShaderMaterial of in _materials.Values) Dress(of);
        double ms = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        Work = Work with { Pictures = Work.Pictures + 1, WorkMs = Work.WorkMs + workMs, WorstWorkMs = Math.Max(Work.WorstWorkMs, workMs), ShowMs = Work.ShowMs + ms, WorstShowMs = Math.Max(Work.WorstShowMs, ms) };
    }

    void Read()
    {
        long started = Stopwatch.GetTimestamp();
        int read = 0;
        while (_reading.TryDequeue(out Int3 chunk))
        {
            _parts.TryGetValue(chunk, out DiagramPart was);
            DiagramPart now = DiagramPart.Read(_of, chunk);
            if (now == null) _parts.Remove(chunk); else _parts[chunk] = now;
            _differs |= now == null ? was != null : !now.Alike(was);
            read++;
            if (Stopwatch.GetElapsedTime(started).TotalMilliseconds > BudgetMs) break;
        }
        if (_reading.Count == 0)
        {
            double hp = 0, max = 0;
            foreach (DiagramPart p in _parts.Values) (hp, max) = (hp + p.Hp, max + p.MaxHp);
            Health = (hp, max);
            if (_differs) Make();
        }
        double ms = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        Work = Work with { Chunks = Work.Chunks + read, ReadMs = Work.ReadMs + ms, WorstReadMs = Math.Max(Work.WorstReadMs, ms) };
    }

    /// <summary>Draws it on a worker from what was read. The points it is painted in are its own, kept: one picture is made at a time.</summary>
    void Make()
    {
        _differs = false;
        DiagramPart[] parts = _parts.Values.ToArray();
        Int3[] sheets = _sheets;
        Diagram last = Shown;
        _making = Task.Run(() =>
        {
            long started = Stopwatch.GetTimestamp();
            Diagram drawn = Diagram.Of(parts, sheets, last);
            if (drawn != null) drawn.Paint(_points); else _points.AsSpan().Fill(0xff000000u);
            Image picture = Image.CreateFromData(Diagram.Width, Diagram.Height, false, Image.Format.Rgba8, MemoryMarshal.AsBytes(_points.AsSpan()));
            picture.GenerateMipmaps();
            return new Made(drawn, picture, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        });
    }

    /// <summary>Its last board is gone: what its picture held is let go.</summary>
    public void Dispose()
    {
        foreach (ShaderMaterial of in _materials.Values) of.Dispose();
        _picture?.Dispose();
    }
}
