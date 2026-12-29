using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using Structure = GalHack.Structures.Structure;

namespace Slice.Construction;

/// <summary>
/// Draws a structure that isn't in the world: what a blueprint still has to build, as its ghost, or a blueprint's picture in the tab. A mesh a
/// chunk, made on workers and handed over a few a frame, so one of 20,000 blocks holds no frame up (its fullest chunk alone takes 40 ms); and an
/// edit makes again only the chunks it reaches (<see cref="Edit"/>).
/// </summary>
public sealed partial class PlanMesh : Node3D
{
    /// <summary>What handing meshes over may take of a frame, ms: one always goes, so it always comes to its end.</summary>
    const double BudgetMs = 2.0;
    /// <summary>Chunks made side by side.</summary>
    const int AtOnce = 3;

    /// <summary>Drawn all over in this, and casting no shadow, as a ghost is. Null: in its own paints.</summary>
    readonly Material _over;
    readonly Dictionary<Int3, MeshInstance3D> _chunks = new();
    /// <summary>Chunks to be made, the next at the end: those an edit reached go before those never drawn yet.</summary>
    readonly List<Int3> _waiting = new();
    /// <summary>What is to change in it once no worker reads it.</summary>
    readonly List<(Int3 Cell, Block Block)> _edits = new();

    /// <summary>The chunks being made, each on a worker with room of its own; the next are begun once all of these are handed over.</summary>
    readonly List<(Int3 Chunk, Task<(ChunkMeshData Made, Godot.Collections.Array Surfaces)> Job)> _making = new();
    /// <summary>Room to make chunks in, not in use.</summary>
    readonly Stack<ChunkMeshData> _room = new();

    public PlanMesh() : this(null) { } // (the engine makes one of its own to read it by)
    public PlanMesh(Material over) => _over = over;

    /// <summary>What it draws, or null. Only <see cref="Edit"/> may change it: workers read it.</summary>
    public Structure Shown { get; private set; }

    /// <summary>Something of it is still to be made or handed over.</summary>
    public bool Busy => _waiting.Count + _edits.Count + _making.Count > 0;

    /// <summary>Told of each chunk as it is handed over (tests).</summary>
    public event Action<Int3, ChunkMeshData> Made;

    /// <summary>The boxes round what is drawn of it now, a chunk's each.</summary>
    public IEnumerable<Aabb> Boxes => _chunks.Values.Select(m => m.Mesh.GetAabb());

    /// <summary>Another structure, or null for none: what was drawn goes now, and this comes over the next frames. It is this one's from here: nothing else may change it.</summary>
    public void Show(Structure s)
    {
        foreach (MeshInstance3D m in _chunks.Values) m.QueueFree();
        _chunks.Clear();
        _waiting.Clear();
        _edits.Clear();
        _making.Clear(); // (what a worker is still at is its own, and goes with it)
        Shown = s;
        if (s != null) _waiting.AddRange(s.Chunks.Keys);
    }

    /// <summary>Blocks of it that go (an empty one) or come: the chunks that reaches are made again next.</summary>
    public void Edit(IEnumerable<(Int3 Cell, Block Block)> blocks) => _edits.AddRange(blocks);

    public override void _Process(double delta)
    {
        if (Busy && IsVisibleInTree()) Draw();
    }

    void Draw()
    {
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < _making.Count && Stopwatch.GetElapsedTime(start).TotalMilliseconds < BudgetMs;)
        {
            var (chunk, job) = _making[i];
            if (!job.IsCompleted) { i++; continue; }
            _making.RemoveAt(i);
            var (made, surfaces) = job.GetAwaiter().GetResult(); // (one that threw throws here)
            Put(chunk, made, surfaces);
            _room.Push(made);
        }
        if (_making.Count > 0) return;
        if (_edits.Count > 0)
        {
            Shown.DirtyChunks.Clear();
            foreach (var (cell, block) in _edits) Shown.Set(cell, block);
            _edits.Clear();
            _waiting.RemoveAll(Shown.DirtyChunks.Contains);
            _waiting.AddRange(Shown.DirtyChunks);
        }
        for (; _waiting.Count > 0 && _making.Count < AtOnce; _waiting.RemoveAt(_waiting.Count - 1))
        {
            Structure of = Shown;
            Int3 chunk = _waiting[^1];
            ChunkMeshData into = _room.TryPop(out ChunkMeshData free) ? free : new ChunkMeshData();
            _making.Add((chunk, Task.Run(() =>
            {
                ChunkMesher.Build(of, chunk, into, colliders: false);
                return (into, ChunkMesher.Surfaces(into));
            })));
        }
    }

    void Put(Int3 chunk, ChunkMeshData made, Godot.Collections.Array surfaces)
    {
        ArrayMesh mesh = ChunkMesher.ToMesh(made, surfaces, displays: _over == null);
        if (mesh == null)
        {
            if (_chunks.Remove(chunk, out MeshInstance3D gone)) gone.QueueFree();
        }
        else if (_chunks.TryGetValue(chunk, out MeshInstance3D m)) m.Mesh = mesh;
        else
        {
            m = new MeshInstance3D { Mesh = mesh, MaterialOverride = _over, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off };
            if (_over != null) m.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            AddChild(_chunks[chunk] = m);
        }
        Made?.Invoke(chunk, made);
    }
}
