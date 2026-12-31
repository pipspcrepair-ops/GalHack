using System.Runtime;
using System.Runtime.CompilerServices;

namespace Slice.Game;

/// <summary>
/// Whether .NET compiles a method with a loop in it once, in full, before it first runs. As it comes it does so twice: quickly at first, and again, in full, as soon as the loop has gone round
/// enough, on the thread that runs it: in the middle of a tick, 5 to 17 ms for a long method (T4.10). The setting is DOTNET_TC_QuickJitForLoops=0 in tools/env.ps1 for all that is played or
/// tested from source (Godot's own program reads no project's settings), and TieredCompilationQuickJitForLoops in Slice.csproj for a build made to be given out, which reads its own.
/// </summary>
public static class CompiledOnce
{
    /// <summary>Seen, not read from a setting: a busy loop is run, and how often its method was compiled is counted.</summary>
    public static readonly int Times = Look();

    public static bool Holds => Times <= 1;

    static int Look()
    {
        long before = JitInfo.GetCompiledMethodCount(currentThread: true);
        before = JitInfo.GetCompiledMethodCount(currentThread: true); // (what the asking itself takes is behind it by now)
        Busy(300_000);
        return (int)(JitInfo.GetCompiledMethodCount(currentThread: true) - before);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Busy(int rounds)
    {
        int sum = 1;
        for (int i = 0; i < rounds; i++) sum = sum * 31 + i;
        return sum | 1;
    }
}
