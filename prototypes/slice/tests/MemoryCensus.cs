using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;

namespace Slice.Tests;

/// <summary>
/// Where the process's memory is (T1.8): the process as Windows counts it, the managed heap, the engine's own allocations,
/// the Windows heaps under them and video memory; and, by holder, the managed bytes each keeps reachable (<see cref="HeapWalk"/>)
/// and what it holds of the engine's (nodes, mesh vertices, collision triangles).
/// </summary>
public static class MemoryCensus
{
    const double Mb = 1048576.0;

    /// <summary>The process at one moment, bytes.</summary>
    public readonly record struct Sample(long Private, long Managed, long ManagedCommitted, long Fragmented, long Engine,
        long HeapsCommitted, long HeapsUsed, long Video, long Textures, long Buffers, long Objects, long Nodes)
    {
        /// <summary>What is neither the managed heap's nor in a Windows heap: the graphics driver, thread stacks, the runtime's own, big blocks.</summary>
        public long Other => Private - ManagedCommitted - HeapsCommitted;

        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"private {Private / Mb:F0} MB = managed committed {ManagedCommitted / Mb:F0} (live {Managed / Mb:F0}, fragmented {Fragmented / Mb:F0}) + Windows heaps committed {HeapsCommitted / Mb:F0} (used {HeapsUsed / Mb:F0}; the engine's own {Engine / Mb:F0}) + other {Other / Mb:F0}; " +
            $"video {Video / Mb:F0} MB (textures {Textures / Mb:F0}, buffers {Buffers / Mb:F0}); objects {Objects}, nodes {Nodes}");

        public string Less(Sample was) => string.Create(CultureInfo.InvariantCulture,
            $"private {(Private - was.Private) / Mb:+0;-0} MB, managed live {(Managed - was.Managed) / Mb:+0;-0} (committed {(ManagedCommitted - was.ManagedCommitted) / Mb:+0;-0}), " +
            $"engine {(Engine - was.Engine) / Mb:+0;-0}, Windows heaps committed {(HeapsCommitted - was.HeapsCommitted) / Mb:+0;-0} (used {(HeapsUsed - was.HeapsUsed) / Mb:+0;-0}), other {(Other - was.Other) / Mb:+0;-0}, " +
            $"video {(Video - was.Video) / Mb:+0;-0} (textures {(Textures - was.Textures) / Mb:+0;-0}, buffers {(Buffers - was.Buffers) / Mb:+0;-0}), nodes {Nodes - was.Nodes:+0;-0}");
    }

    /// <summary>The process now (the managed heap read as it stands; a caller that wants only what is live collects first).</summary>
    public static Sample Now()
    {
        var me = System.Diagnostics.Process.GetCurrentProcess();
        me.Refresh();
        GCMemoryInfo gc = GC.GetGCMemoryInfo();
        var (committed, used) = Heaps();
        return new Sample(me.PrivateMemorySize64, GC.GetTotalMemory(false), gc.TotalCommittedBytes, gc.FragmentedBytes, (long)OS.GetStaticMemoryUsage(),
            committed, used, (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed),
            (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TextureMemUsed), (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.BufferMemUsed),
            (long)Performance.GetMonitor(Performance.Monitor.ObjectCount), (long)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount));
    }

    /// <summary>The managed heap's generations after the last collection: size and free space in each, MB.</summary>
    public static string Generations()
    {
        GCMemoryInfo gc = GC.GetGCMemoryInfo();
        string[] names = { "gen0", "gen1", "gen2", "large", "pinned" };
        return string.Join(", ", gc.GenerationInfo.ToArray().Select((g, i) => string.Create(CultureInfo.InvariantCulture,
            $"{names[i]} {g.SizeAfterBytes / Mb:F0} (free {g.FragmentationAfterBytes / Mb:F0})"))) + string.Create(CultureInfo.InvariantCulture, $"; committed {gc.TotalCommittedBytes / Mb:F0} MB, collection {gc.Index} ({gc.Generation}, {(gc.Compacted ? "compacted" : "swept")})");
    }

    /// <summary>Everything unreachable collected and compacted, the large objects too, and the finalizers run (what they let go of the engine frees over the next frames).</summary>
    public static void Collect()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct HeapSummaryInfo { public uint cb; public nuint cbAllocated, cbCommitted, cbReserved, cbMaxReserve; }

    [DllImport("kernel32.dll")] static extern uint GetProcessHeaps(uint count, IntPtr[] heaps);
    [DllImport("kernel32.dll")] static extern int HeapSummary(IntPtr heap, uint flags, ref HeapSummaryInfo summary);

    [StructLayout(LayoutKind.Sequential)]
    struct HeapEntry { public IntPtr lpData; public uint cbData; public byte cbOverhead, iRegionIndex; public ushort wFlags; public IntPtr a, b, c, d; }

    [DllImport("kernel32.dll")] static extern int HeapWalk(IntPtr heap, ref HeapEntry entry);
    [DllImport("kernel32.dll")] static extern IntPtr GetProcessHeap();
    [DllImport("kernel32.dll")] static extern int HeapLock(IntPtr heap);
    [DllImport("kernel32.dll")] static extern int HeapUnlock(IntPtr heap);

    /// <summary>
    /// What is in use in the Windows heaps, the engine's own allocations told from everyone else's (the engine's debug allocator
    /// writes each allocation's size in the block's first 8 bytes, 16 before the data), by block size (powers of two), with the
    /// commonest exact sizes of the others' large blocks: a heap doesn't know who allocated, but a size often names it.
    /// </summary>
    public static string HeapBlocks()
    {
        uint n = GetProcessHeaps(0, null);
        var heaps = new IntPtr[n + 8];
        n = GetProcessHeaps((uint)heaps.Length, heaps);
        var bySize = new SortedDictionary<int, (long Engine, long Others)>();
        var large = new Dictionary<uint, int>();
        var byHeap = new List<string>();
        IntPtr process = GetProcessHeap();
        for (int i = 0; i < n; i++)
        {
            if (HeapLock(heaps[i]) == 0) continue;
            long mine = 0, theirs = 0;
            try
            {
                var e = new HeapEntry();
                while (HeapWalk(heaps[i], ref e) != 0)
                {
                    if ((e.wFlags & 0x4) == 0) continue; // PROCESS_HEAP_ENTRY_BUSY
                    bool engine = e.cbData >= 16 && Marshal.ReadInt64(e.lpData) == e.cbData - 16;
                    int bin = e.cbData <= 1 ? 0 : 64 - System.Numerics.BitOperations.LeadingZeroCount((ulong)e.cbData - 1);
                    var (g, o) = bySize.GetValueOrDefault(bin);
                    bySize[bin] = engine ? (g + e.cbData, o) : (g, o + e.cbData);
                    if (engine) mine += e.cbData; else theirs += e.cbData;
                    if (!engine && e.cbData >= 1 << 20) large[e.cbData] = large.GetValueOrDefault(e.cbData) + 1;
                }
            }
            finally { HeapUnlock(heaps[i]); }
            if (mine + theirs >= 8 * 1048576L) byHeap.Add(string.Create(CultureInfo.InvariantCulture, $"{(heaps[i] == process ? "the process heap" : $"heap {i}")} {mine / Mb:F0}/{theirs / Mb:F0}"));
        }
        static string Size(long b) => b >= 1 << 20 ? $"{b >> 20} MB" : b >= 1024 ? $"{b >> 10} KB" : $"{b} B";
        string bins = string.Join(", ", bySize.Where(kv => kv.Value.Engine + kv.Value.Others >= 32 * 1048576L).Select(kv => string.Create(CultureInfo.InvariantCulture,
            $"to {Size(1L << kv.Key)} {kv.Value.Engine / Mb:F0}/{kv.Value.Others / Mb:F0}")));
        string sizes = string.Join(", ", large.OrderByDescending(kv => (long)kv.Key * kv.Value).Take(8).Select(kv => string.Create(CultureInfo.InvariantCulture, $"{kv.Value} x {kv.Key / Mb:F2} MB")));
        return string.Create(CultureInfo.InvariantCulture, $"in use: the engine's {bySize.Values.Sum(v => v.Engine) / Mb:F0} MB, others' {bySize.Values.Sum(v => v.Others) / Mb:F0} MB; by heap (engine/others MB): {string.Join(", ", byHeap)}; by block size (bins over 32 MB): {bins}; others' large blocks: {sizes}");
    }

    /// <summary>Pipelines the renderer has compiled so far (each a driver object held in the process's memory).</summary>
    public static string Pipelines() => string.Create(CultureInfo.InvariantCulture,
        $"pipelines compiled: canvas {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsCanvas)}, mesh {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsMesh)}, surface {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsSurface)}, draw {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsDraw)}, specialization {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsSpecialization)}");

    /// <summary>Every Windows heap of the process (the C runtime's, the engine's allocations sit in): committed and in use.</summary>
    static (long Committed, long Used) Heaps()
    {
        uint n = GetProcessHeaps(0, null);
        var heaps = new IntPtr[n + 8];
        n = GetProcessHeaps((uint)heaps.Length, heaps);
        long committed = 0, used = 0;
        for (int i = 0; i < n; i++)
        {
            var s = new HeapSummaryInfo { cb = (uint)Marshal.SizeOf<HeapSummaryInfo>() };
            if (HeapSummary(heaps[i], 0, ref s) == 0) continue;
            committed += (long)s.cbCommitted;
            used += (long)s.cbAllocated;
        }
        return (committed, used);
    }

    /// <summary>One holder's share: the managed bytes and objects first reached from it, and the engine's things under its node.</summary>
    public readonly record struct Share(string Name, long Bytes, long Count, int Nodes, long Vertices, long Triangles, long Instances, string Types = "")
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"{Name} {Bytes / Mb:F0} MB managed ({Count} objects){(Nodes > 0 ? $", {Nodes} nodes, {Vertices / 1000} k mesh vertices, {Triangles / 1000} k collision triangles, {Instances} multimesh instances" : "")}{(Types.Length > 0 ? "; most in " + Types : "")}");
    }

    /// <summary>
    /// Each holder's share, walked in the order given (what two hold goes to the first), then the statics of every type in the game,
    /// by type. The holders' engine things are counted under their node when the root is one.
    /// </summary>
    public static List<Share> Shares(IEnumerable<(string Name, object Root)> holders, int topStatics = 8)
    {
        var walk = new HeapWalk { ByType = new Dictionary<Type, long>() };
        var shares = new List<Share>();
        var counted = new HashSet<ulong>();
        foreach (var (name, root) in holders)
        {
            if (root == null) continue;
            long b0 = walk.Bytes, c0 = walk.Count;
            walk.ByType.Clear();
            walk.From(root);
            var (nodes, verts, tris, inst) = root is Node n && GodotObject.IsInstanceValid(n) ? Engine(n, counted) : (0, 0L, 0L, 0L);
            string types = string.Join(", ", walk.ByType.Where(kv => kv.Value >= 8 * 1048576L).OrderByDescending(kv => kv.Value).Take(6)
                .Select(kv => string.Create(CultureInfo.InvariantCulture, $"{Short(kv.Key)} {kv.Value / Mb:F0}")));
            shares.Add(new Share(name, walk.Bytes - b0, walk.Count - c0, nodes, verts, tris, inst, types));
        }
        walk.ByType = null;
        var statics = new List<Share>();
        foreach (Type t in typeof(MemoryCensus).Assembly.GetTypes())
        {
            if (t.ContainsGenericParameters) continue;
            long b0 = walk.Bytes, c0 = walk.Count;
            foreach (FieldInfo f in t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (f.IsLiteral || f.FieldType.IsPointer) continue;
                object v;
                try { v = f.GetValue(null); } catch { continue; }
                if (v != null && !f.FieldType.IsPrimitive) walk.From(v);
            }
            if (walk.Bytes > b0) statics.Add(new Share($"static {t.FullName}", walk.Bytes - b0, walk.Count - c0, 0, 0, 0, 0));
        }
        shares.Add(new Share("statics (every type's)", statics.Sum(s => s.Bytes), statics.Sum(s => s.Count), 0, 0, 0, 0));
        shares.AddRange(statics.OrderByDescending(s => s.Bytes).Take(topStatics));
        return shares;
    }

    /// <summary>A type's name with its generic arguments, short.</summary>
    static string Short(Type t) => t.IsGenericType ? $"{t.Name.Split('`')[0]}<{string.Join(",", t.GetGenericArguments().Select(Short))}>" : t.IsArray ? Short(t.GetElementType()) + "[]" : t.Name;

    /// <summary>
    /// The engine's things under a node not counted for an earlier holder (<paramref name="counted"/>: nodes, meshes and shapes by
    /// id): nodes, vertices of each distinct mesh drawn, collision shapes' triangles (or height samples), multimesh instances.
    /// </summary>
    static (int Nodes, long Vertices, long Triangles, long Instances) Engine(Node root, HashSet<ulong> counted)
    {
        int nodes = 0;
        long verts = 0, tris = 0, inst = 0;
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            if (!counted.Add(n.GetInstanceId())) continue;
            nodes++;
            switch (n)
            {
                case MeshInstance3D { Mesh: { } m } when counted.Add(m.GetInstanceId()):
                    for (int s = 0; s < m.GetSurfaceCount(); s++) verts += m is ArrayMesh am ? am.SurfaceGetArrayLen(s) : 0;
                    break;
                case MultiMeshInstance3D { Multimesh: { } mm } when counted.Add(mm.GetInstanceId()):
                    inst += mm.InstanceCount;
                    break;
                case CollisionShape3D { Shape: { } sh } when counted.Add(sh.GetInstanceId()):
                    tris += sh switch { ConcavePolygonShape3D c => c.Data.Length / 3, HeightMapShape3D h => (long)h.MapWidth * h.MapDepth, _ => 0 };
                    break;
            }
            foreach (Node k in n.GetChildren(true)) stack.Push(k);
        }
        return (nodes, verts, tris, inst);
    }

    /// <summary>
    /// What still holds each of these that should be gone, printed (<see cref="WhoHolds"/>). Weak handles in, and none of them made strong
    /// in the caller: a scenario is an iterator, which keeps its locals, so one that looked for itself became the holder.
    /// </summary>
    public static void PrintHolders(IEnumerable<(string What, WeakReference Ref)> gone, Node tree)
    {
        foreach (var (what, at) in gone)
            if (at.Target is { } o) GD.Print($"    {what} held by: {WhoHolds(o, tree)}");
    }

    /// <summary>
    /// What still reaches an object that should be gone: a path to it from every type's statics, or from under a node
    /// (the game's tree), as field names. Empty when nothing reaches it.
    /// </summary>
    public static string WhoHolds(object target, Node tree)
    {
        var walk = new HeapWalk { Track = true };
        foreach (var (name, root) in Roots(tree))
        {
            walk.From(root, name, everyNode: true);
            if (walk.Path(target) is { } path) return path;
        }
        return "nothing walkable (a thread's stack, a task, or an engine callable's handle)";
    }

    /// <summary>
    /// The pool's threads gone home (the runtime retires one idle for 20 s; 45 s at most, by the clock, with nothing given them to do),
    /// then collected. Each keeps its own scratch while it lives, at the size its biggest job took it to: the meshers' and chunks' buffers (1 to 2 MB),
    /// the route searches' tables (65,536 cells at most, about 5 MB), ArrayPool's arrays. No world's, and no walk reaches them. 37 threads (the most
    /// seen, on 16 cores) held 383 MB of it at the worst, 10 MB each, usually 60 to 100 in all and no more from trip to trip, all gone as they
    /// retired, so a level read with however many happened to be awake says how many they were, not what was left behind.
    /// </summary>
    public static IEnumerable<int> Rested()
    {
        Collect();
        yield return 0;
        Collect();
        long before = GC.GetTotalMemory(false);
        int threads = System.Threading.ThreadPool.ThreadCount;
        for (var clock = System.Diagnostics.Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < 45 && System.Threading.ThreadPool.ThreadCount > 0;) yield return 0;
        Collect();
        yield return 0;
        Collect();
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"    (the pool's threads' own scratch: {threads} of them at {before / Mb:F0} MB managed, {System.Threading.ThreadPool.ThreadCount} at {GC.GetTotalMemory(false) / Mb:F0} MB)"));
    }

    /// <summary>The managed bytes reached from one holder.</summary>
    public static long Reached(object root)
    {
        var walk = new HeapWalk();
        walk.From(root);
        return walk.Bytes;
    }

    /// <summary>Everything reached from every root, by type: the objects and their bytes (two taken apart say what a step left behind).</summary>
    public static Dictionary<Type, (long Bytes, long Count)> ByType(Node tree, out Dictionary<string, int> kb)
    {
        var walk = new HeapWalk { ByType = new(), CountByType = new() };
        kb = new(); // by the root each was first reached from, KB
        foreach (var (name, root) in Roots(tree))
        {
            long before = walk.Bytes;
            walk.From(root, name, everyNode: true);
            string by = name.StartsWith("engine object") ? string.Join(' ', name.Split(' ').Take(3)) : name;
            kb[by] = kb.GetValueOrDefault(by) + (int)((walk.Bytes - before) >> 10);
        }
        return walk.ByType.ToDictionary(kv => kv.Key, kv => (kv.Value, walk.CountByType[kv.Key]));
    }

    /// <summary>The types that grew or shrank most from one <see cref="ByType"/> to the next, and all of them together.</summary>
    public static string Grown(Dictionary<Type, (long Bytes, long Count)> was, Dictionary<Type, (long Bytes, long Count)> now, int top = 14) =>
        string.Create(CultureInfo.InvariantCulture, $"reached {now.Values.Sum(v => v.Bytes) / Mb:F1} MB ({(now.Values.Sum(v => v.Bytes) - was.Values.Sum(v => v.Bytes)) / Mb:+0.0;-0.0}): ")
        + string.Join(", ", now.Keys.Union(was.Keys).Select(t => (Type: t, Bytes: now.GetValueOrDefault(t).Bytes - was.GetValueOrDefault(t).Bytes, Count: now.GetValueOrDefault(t).Count - was.GetValueOrDefault(t).Count))
            .Where(d => d.Bytes != 0).OrderByDescending(d => Math.Abs(d.Bytes)).Take(top).Select(d => string.Create(CultureInfo.InvariantCulture, $"{Short(d.Type)} {d.Bytes / 1024.0:+0;-0} KB ({d.Count:+0;-0;0})")));

    /// <summary>The nodes under each of a node's branches, two deep, by path (two taken apart say where nodes were left).</summary>
    public static Dictionary<string, int> Branches(Node root, int deep = 4)
    {
        var count = new Dictionary<string, int>();
        void Walk(Node n, string path, int depth)
        {
            string at = depth <= deep ? $"{path}/{(n.Name.ToString().Contains('@') ? n.GetType().Name : n.Name)}" : path;
            count[at] = count.GetValueOrDefault(at) + 1;
            foreach (Node k in n.GetChildren(true)) Walk(k, at, depth + 1);
        }
        Walk(root, "", 0);
        return count;
    }

    public static string Grown(Dictionary<string, int> was, Dictionary<string, int> now, int top = 12) =>
        string.Join(", ", now.Keys.Union(was.Keys).Select(k => (Key: k, By: now.GetValueOrDefault(k) - was.GetValueOrDefault(k))).Where(d => d.By != 0)
            .OrderByDescending(d => Math.Abs(d.By)).Take(top).Select(d => $"{d.Key} {d.By:+0;-0}"));

    /// <summary>
    /// Where a walk of what is alive starts: every assembly's statics (a WeakReference's target isn't followed: it doesn't hold), the
    /// tree, then every engine object's managed side still alive (the engine holds a handle to each, strong while it holds the object).
    /// </summary>
    static IEnumerable<(string Name, object Root)> Roots(Node tree)
    {
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type[] types;
            try { types = a.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
            foreach (Type t in types)
            {
                if (t.ContainsGenericParameters) continue;
                foreach (FieldInfo f in t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.IsLiteral || f.FieldType.IsPointer || f.FieldType.IsPrimitive) continue;
                    object v;
                    try { v = f.GetValue(null); } catch { continue; }
                    if (v != null) yield return ($"static {t.Name}.{f.Name}", v);
                }
            }
        }
        yield return (tree.Name, tree);
        if (typeof(GodotObject).Assembly.GetType("Godot.DisposablesTracker")?.GetField("GodotObjectInstances", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) is IDictionary all)
            foreach (object key in all.Keys)
                if (key is WeakReference<GodotObject> w && w.TryGetTarget(out GodotObject g))
                    yield return ($"engine object {g.GetType().Name} {(GodotObject.IsInstanceValid(g) ? g.GetInstanceId().ToString() : "(freed)")}", g);
    }
}

/// <summary>
/// The managed objects reachable from a root, each counted once across every root walked (so holders walked one after another each
/// get what is first reached from them), with their sizes as the runtime allocates them. An engine object's wrapper is counted, but
/// the walk goes into it only when it is the root, a node under the root, or not a node (a resource): so a holder never takes in the
/// game through a link back to it.
/// </summary>
public sealed class HeapWalk
{
    readonly HashSet<object> _seen = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<object, (object From, string Field)> _from = new(ReferenceEqualityComparer.Instance);
    /// <summary>Nodes reached but not gone into (outside the root they were reached from): gone into when a later root holds them.</summary>
    readonly HashSet<Node> _skipped = new(ReferenceEqualityComparer.Instance);
    public long Bytes, Count;

    /// <summary>When set, the bytes reached by type.</summary>
    public Dictionary<Type, long> ByType;

    /// <summary>When set (with <see cref="ByType"/>), the objects reached by type.</summary>
    public Dictionary<Type, long> CountByType;

    /// <summary>Keep where each object was reached from (<see cref="Path"/>).</summary>
    public bool Track;

    static readonly Dictionary<Type, Plan> Plans = new();

    sealed class Plan
    {
        public FieldInfo[] Refs; // fields holding references, directly or in a struct
    }

    public void From(object root, string name = "root", bool everyNode = false)
    {
        Node under = root as Node;
        var stack = new Stack<object>();
        if (Visit(root) || root is Node r && _skipped.Remove(r)) { stack.Push(root); if (Track) _from.TryAdd(root, (null, name)); }
        while (stack.Count > 0)
        {
            object o = stack.Pop();
            Type t = o.GetType();
            if (o is Node n && !ReferenceEquals(o, root) && !everyNode && (under == null || !GodotObject.IsInstanceValid(n) || !under.IsAncestorOf(n)))
            {
                _skipped.Add(n);
                continue;
            }
            if (o is Node node && everyNode && GodotObject.IsInstanceValid(node))
                foreach (Node k in node.GetChildren(true)) Push(stack, o, "child " + k.Name, k);
            if (t.IsArray)
            {
                Type e = t.GetElementType();
                if (e.IsPrimitive || e.IsPointer || e.IsEnum || (e.IsValueType && !HasRefs(e))) continue;
                try
                {
                    if (!e.IsValueType && o is object[] refs)
                    {
                        for (int i = 0; i < refs.Length; i++) Push(stack, o, "[]", refs[i]);
                    }
                    else foreach (object v in (Array)o) Into(stack, o, "[]", v);
                }
                catch (Exception) { } // changed under the walk on a worker: what was read so far counts
                continue;
            }
            foreach (FieldInfo f in PlanOf(t).Refs)
            {
                object v;
                try { v = f.GetValue(o); } catch { continue; }
                Into(stack, o, f.Name, v);
            }
            // A weak table holds each value for as long as its key lives, by a handle no field shows.
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(ConditionalWeakTable<,>))
                foreach (object entry in (IEnumerable)o)
                    Into(stack, o, "weak value", entry.GetType().GetProperty("Value").GetValue(entry));
        }
    }

    /// <summary>A field's value: a reference is pushed; a struct holding references is looked into in place (it is part of its holder's size).</summary>
    void Into(Stack<object> stack, object from, string field, object v)
    {
        if (v == null) return;
        Type t = v.GetType();
        if (!t.IsValueType) { Push(stack, from, field, v); return; }
        if (!HasRefs(t)) return;
        foreach (FieldInfo f in PlanOf(t).Refs)
        {
            object w;
            try { w = f.GetValue(v); } catch { continue; }
            Into(stack, from, field + "." + f.Name, w);
        }
    }

    void Push(Stack<object> stack, object from, string field, object v)
    {
        if (v == null || v is MemberInfo || v is Assembly || v is Module || v is Pointer) return;
        if (!Visit(v) && !(v is Node n && _skipped.Remove(n))) return;
        if (Track) _from[v] = (from, field);
        stack.Push(v);
    }

    bool Visit(object o)
    {
        if (!_seen.Add(o)) return false;
        Count++;
        long size = SizeOf(o);
        Bytes += size;
        if (ByType != null) { Type t = o.GetType(); ByType[t] = ByType.GetValueOrDefault(t) + size; if (CountByType != null) CountByType[t] = CountByType.GetValueOrDefault(t) + 1; }
        return true;
    }

    /// <summary>The fields from the root to an object reached, or null when it wasn't.</summary>
    public string Path(object target)
    {
        if (!_from.ContainsKey(target)) return null;
        var parts = new List<string>();
        for (object o = target; o != null && _from.TryGetValue(o, out var f); o = f.From)
        {
            parts.Add($"{f.Field} ({o.GetType().Name})");
            if (parts.Count > 40) break;
        }
        parts.Reverse();
        return string.Join(" > ", parts);
    }

    /// <summary>
    /// The runtime's own count of an object's data (CoreLib's internal RuntimeHelpers.GetRawObjectDataSize, read by reflection):
    /// no object is made to measure one (an uninitialised object of a type with a finalizer once corrupted the heap).
    /// </summary>
    static readonly Func<object, nuint> RawSize = typeof(RuntimeHelpers).GetMethod("GetRawObjectDataSize", BindingFlags.Static | BindingFlags.NonPublic)
        .CreateDelegate<Func<object, nuint>>();

    /// <summary>An object's size on the heap: its header and method table (16 bytes) and its data, 24 at the least.</summary>
    static long SizeOf(object o) => Math.Max(24, ((long)RawSize(o) + 16 + 7) & ~7L);

    static bool HasRefs(Type t) => PlanOf(t).Refs.Length > 0;

    static Plan PlanOf(Type t)
    {
        lock (Plans)
        {
            if (Plans.TryGetValue(t, out Plan p)) return p;
            var refs = new List<FieldInfo>();
            for (Type b = t; b != null && b != typeof(object) && b != typeof(ValueType); b = b.BaseType)
                foreach (FieldInfo f in b.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    Type ft = f.FieldType;
                    if (ft.IsPrimitive || ft.IsPointer || ft.IsEnum || ft == typeof(IntPtr) || ft == typeof(UIntPtr)) continue;
                    if (ft.IsValueType && !ft.IsGenericParameter && ft != t && !RefsIn(ft, 0)) continue;
                    refs.Add(f);
                }
            p = new Plan { Refs = refs.ToArray() };
            Plans[t] = p;
            return p;
        }
    }

    /// <summary>Whether a struct holds a reference anywhere inside it.</summary>
    static bool RefsIn(Type t, int depth)
    {
        if (depth > 8) return true;
        foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            Type ft = f.FieldType;
            if (ft.IsPrimitive || ft.IsPointer || ft.IsEnum || ft == typeof(IntPtr) || ft == typeof(UIntPtr)) continue;
            if (!ft.IsValueType || RefsIn(ft, depth + 1)) return true;
        }
        return false;
    }
}
