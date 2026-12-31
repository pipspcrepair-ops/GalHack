using System.Diagnostics;
using Godot;

namespace Slice.Game;

/// <summary>
/// Keeps the engine's sound mixer from reading what has been freed. A sound's way to its bus (how loud, on which) is replaced by a new one whenever it changes, a 3D sound's every tick;
/// the mixer, on a thread of its own, copies the one it finds with nothing held, and the main thread frees the replaced one at the second <c>AudioServer::update</c> after, a frame
/// or two on, whether or not the mixer is done with it. Held up between the two by a busy machine, it read memory that was something else by then, and the game was gone (31 Dec 2026;
/// Godot 4.7.2, its issue 124217, open).
///
/// The mixer runs with the sound driver's lock held, so taking that lock waits a mix out. Taken once in every turn of the main loop it stands between any replacing and its freeing:
/// a mix that could have found the old one is over by then, and none after finds it. (Freeing waits for the second update, so it is no matter where in the turn it is taken, nor how many
/// physics ticks the turn has.)
/// </summary>
public partial class SoundGuard : Node
{
    /// <summary>How long the last mix was waited for, and the longest since <see cref="Reset"/>, ms.</summary>
    public double LastMs { get; private set; }
    public double WorstMs { get; private set; }

    /// <summary>All of it, ms, and over how many turns.</summary>
    public double TotalMs { get; private set; }
    public int Turns { get; private set; }

    static readonly StringName Named = "Sound guard";

    /// <summary>The one of this tree, put in if there is none: it goes on from game to game, and while the tree is held.</summary>
    public static SoundGuard Of(SceneTree tree)
    {
        if (tree.Root.GetNodeOrNull<SoundGuard>(Named.ToString()) is { } there) return there;
        var guard = new SoundGuard { Name = Named, ProcessMode = ProcessModeEnum.Always };
        tree.Root.CallDeferred(Node.MethodName.AddChild, guard);
        return guard;
    }

    public void Reset() => (WorstMs, TotalMs, Turns) = (0, 0, 0);

    public override void _Process(double delta)
    {
        long at = Stopwatch.GetTimestamp();
        AudioServer.Lock();
        AudioServer.Unlock();
        LastMs = Stopwatch.GetElapsedTime(at).TotalMilliseconds;
        TotalMs += LastMs;
        Turns++;
        if (LastMs > WorstMs) WorstMs = LastMs;
    }
}
