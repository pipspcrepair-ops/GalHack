using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Runtime.CompilerServices;
using System.Threading;
using GalHack.Testing;

namespace Slice.Game;

/// <summary>
/// All of the game's own code is compiled by spare threads as the program starts, while the menu is up and a world loads: what is done for the first time in play (the first hole dug, tree felled or
/// page opened, a visiting ship) then finds its code there. .NET compiles a method as it is first called, on the thread that calls it: 20 to 60 ms of a tick for each of those (T4.10).
/// With <see cref="CompiledOnce"/>, which keeps a busy loop's method from being compiled over again.
/// <para>
/// What it asks for: every method of the game's and of Godot's classes for C#, and .NET's own generics as the game names them (a dictionary by <see cref="GalHack.Structures.Int3"/>), read from
/// the tables of the code itself: listing them by reflection would leave an object for each. The tests' own code is left out. Nothing is run by it, no static constructor either.
/// What stays: a generic of .NET's that only .NET's own code names (the sorter behind an OrderBy), 5 to 8 ms the first time.
/// </para>
/// </summary>
public static class AheadOfTime
{
    /// <summary>How many threads it takes, each giving way to all else that runs.</summary>
    static int Threads => Math.Clamp(System.Environment.ProcessorCount / 4, 1, 3);

    static int _left;
    static volatile bool _stop;
    static bool _begun;

    /// <summary>Whether all of it is compiled (or, on a machine that can't, given up).</summary>
    public static bool Done => _begun && Volatile.Read(ref _left) == 0;

    /// <summary>What it did, for the log.</summary>
    public static string Said { get; private set; } = "not begun";

    /// <summary>Begins, once for as long as the program runs.</summary>
    public static void Begin()
    {
        if (_begun) return;
        _begun = true;
        _left = 1;
        Wildlife.Shutdown.Closes += () => _stop = true; // (each thread ends after the method it is at)
        new Thread(Run) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Ahead of time" }.Start();
    }

    static void Run()
    {
        var clock = Stopwatch.StartNew();
        var asked = new ConcurrentQueue<(Module Of, int Token)>();
        int refused = 0;
        string why = null;
        double compiling = 0;
        object gate = new();
        void Work()
        {
            TimeSpan before = System.Runtime.JitInfo.GetCompilationTime(currentThread: true);
            while (!_stop && asked.TryDequeue(out var m))
            {
                try { Compile(m.Of, m.Token); }
                catch (Exception e)
                {
                    lock (gate) (refused, why) = (refused + 1, why ?? $"{m.Token:x8} {e.GetType().Name}: {e.Message}");
                }
            }
            lock (gate) compiling += (System.Runtime.JitInfo.GetCompilationTime(currentThread: true) - before).TotalSeconds;
        }
        try
        {
            List(typeof(AheadOfTime).Assembly, generics: true, asked);
            List(typeof(Godot.Node).Assembly, generics: false, asked);
        }
        catch (Exception e) { (refused, why) = (1, $"{e.GetType().Name}: {e.Message}"); }
        int all = asked.Count;
        var others = Enumerable.Range(1, Threads - 1).Select(_ => new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Ahead of time" }).ToList();
        others.ForEach(t => t.Start());
        Work();
        others.ForEach(t => t.Join());
        Said = $"{all} methods and generics in {clock.Elapsed.TotalSeconds:F1} s on {Threads} threads, {compiling:F1} s of compiling{(refused > 0 ? $"; {refused} REFUSED, the first {why}" : "")}{(_stop ? "; stopped" : "")}";
        Volatile.Write(ref _left, 0);
        if (!_stop) Godot.GD.Print($"code: compiled ahead of its first use: {Said}");
    }

    /// <summary>All of an assembly's own methods that are no generics themselves, and the closed generics it names.</summary>
    static unsafe void List(Assembly of, bool generics, ConcurrentQueue<(Module, int)> into)
    {
        if (!of.TryGetRawMetadata(out byte* at, out int length)) throw new InvalidOperationException($"no tables to read in {of.GetName().Name}");
        var md = new MetadataReader(at, length);
        Module module = of.ManifestModule;
        foreach (TypeDefinitionHandle h in md.TypeDefinitions)
        {
            TypeDefinition t = md.GetTypeDefinition(h), top = t;
            while (!top.GetDeclaringType().IsNil) top = md.GetTypeDefinition(top.GetDeclaringType());
            string space = md.GetString(top.Namespace);
            if (t.GetGenericParameters().Count > 0 || space.EndsWith(".Tests") || space == typeof(Checks).Namespace) continue;
            foreach (MethodDefinitionHandle m in t.GetMethods())
            {
                MethodDefinition method = md.GetMethodDefinition(m);
                if (method.RelativeVirtualAddress != 0 && method.GetGenericParameters().Count == 0) into.Enqueue((module, MetadataTokens.GetToken(m)));
            }
        }
        if (!generics) return;
        var open = new Open();
        for (int i = 1; i <= md.GetTableRowCount(TableIndex.TypeSpec); i++)
            if (MetadataTokens.TypeSpecificationHandle(i) is var h && !md.GetTypeSpecification(h).DecodeSignature(open, null)) into.Enqueue((module, MetadataTokens.GetToken(h)));
        for (int i = 1; i <= md.GetTableRowCount(TableIndex.MethodSpec); i++)
        {
            MethodSpecificationHandle h = MetadataTokens.MethodSpecificationHandle(i);
            MethodSpecification method = md.GetMethodSpecification(h);
            // (A closed method of a class that is open where it is named stays open too.)
            bool stays = method.Method.Kind == HandleKind.MemberReference && md.GetMemberReference((MemberReferenceHandle)method.Method).Parent is { Kind: HandleKind.TypeSpecification } parent
                && md.GetTypeSpecification((TypeSpecificationHandle)parent).DecodeSignature(open, null);
            if (!stays && !method.DecodeSignature(open, null).Any(x => x)) into.Enqueue((module, MetadataTokens.GetToken(h)));
        }
    }

    static void Compile(Module of, int token)
    {
        switch ((TableIndex)(token >> 24))
        {
            case TableIndex.MethodDef:
                Prepare(of.ModuleHandle.GetRuntimeMethodHandleFromMetadataToken(token), null);
                break;
            case TableIndex.MethodSpec:
                MethodBase method = of.ResolveMethod(token);
                if (method.ContainsGenericParameters) break;
                Type[] its = method.DeclaringType is { IsGenericType: true } d ? d.GenericTypeArguments : Type.EmptyTypes;
                Prepare(method.MethodHandle, its.Concat(method.GetGenericArguments()));
                break;
            case TableIndex.TypeSpec:
                Type type = of.ResolveType(token);
                // (Of classes alone .NET shares one code, which is compiled already; a delegate has none.)
                if (!type.IsGenericType || type.ContainsGenericParameters || type.IsInterface || typeof(Delegate).IsAssignableFrom(type) || !type.GenericTypeArguments.Any(a => a.IsValueType)) break;
                const BindingFlags Own = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
                foreach (MethodBase m in type.GetMethods(Own).Cast<MethodBase>().Concat(type.GetConstructors(Own)))
                    if (!m.IsAbstract && !m.ContainsGenericParameters && !_stop) Prepare(m.MethodHandle, type.GenericTypeArguments);
                break;
        }
    }

    static void Prepare(RuntimeMethodHandle method, IEnumerable<Type> of)
    {
        method.GetFunctionPointer(); // (without an address asked for first, a method called through an interface or a base class is passed over in silence)
        if (of == null) RuntimeHelpers.PrepareMethod(method);
        else RuntimeHelpers.PrepareMethod(method, of.Select(t => t.TypeHandle).ToArray());
    }

    /// <summary>Whether a signature leaves a type open: true for one that names a parameter of the method or class it stands in.</summary>
    sealed class Open : ISignatureTypeProvider<bool, object>
    {
        public bool GetArrayType(bool element, ArrayShape shape) => element;
        public bool GetByReferenceType(bool element) => element;
        public bool GetFunctionPointerType(MethodSignature<bool> signature) => true;
        public bool GetGenericInstantiation(bool generic, ImmutableArray<bool> arguments) => generic || arguments.Any(x => x);
        public bool GetGenericMethodParameter(object context, int index) => true;
        public bool GetGenericTypeParameter(object context, int index) => true;
        public bool GetModifiedType(bool modifier, bool unmodified, bool required) => unmodified;
        public bool GetPinnedType(bool element) => element;
        public bool GetPointerType(bool element) => element;
        public bool GetPrimitiveType(PrimitiveTypeCode code) => false;
        public bool GetSZArrayType(bool element) => element;
        public bool GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte kind) => false;
        public bool GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte kind) => false;
        public bool GetTypeFromSpecification(MetadataReader reader, object context, TypeSpecificationHandle handle, byte kind) => reader.GetTypeSpecification(handle).DecodeSignature(this, context);
    }
}
