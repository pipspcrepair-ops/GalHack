using System;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A run past its time limit fails with its own exit code, never a crash: a child run of this scene (--overrun) sets a
/// 3-second limit and then holds its main thread in managed code; it must end with exit code 1 and the watchdog's line.
/// And a run in which something threw and nobody caught it fails (<see cref="Thrown"/>), though its own checks all pass and it asks to
/// quit with 0: a child run (--throws) whose _Process throws a dozen times, a job of whose throws on a worker thread, which has one thrown inside
/// the engine's own code, and which throws once more in the very frame it quits. One FAIL line for each place, not for each time.
/// So does one in which the physics had no room for a body, a pair or a contact: a child run (--fills) drops a heap of boxes in worlds made
/// with room for too few. The engine only warns, and things go through each other from there on.
/// And one closed with work still using the engine on other threads waits for it (<see cref="Wildlife.Shutdown"/>): a child run (--works).
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/BackstopTest.tscn
/// </summary>
public partial class BackstopTest : Node
{
    public override void _Ready()
    {
        if (OS.GetCmdlineUserArgs().Contains("--overrun")) { Overrun(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--throws")) { Backstop.Limit(1); SetProcess(true); return; }
        if (OS.GetCmdlineUserArgs().Contains("--fills")) { Backstop.Limit(1); Fill(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--works")) { Backstop.Limit(1); SetProcess(false); Works(); return; }
        SetProcess(false);
        Backstop.Limit(3);
        var (code, text) = Child("--overrun");
        Check(code == 1, $"a run past its time limit, its main thread busy in managed code, exits with its own code 1 (exit {code}, 0x{code:X8})");
        Check(text.Contains("watchdog"), "and it says it ran out of time");

        (code, text) = Child("--throws");
        string[] fails = Regex.Matches(text, @"^  FAIL  (.*?)\r?$", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToArray();
        int In(string method, string at = "at") => fails.Count(f => f.StartsWith($"an exception nobody caught: InvalidOperationException {at} BackstopTest.{method},") && f.Contains("(BackstopTest.cs:"));
        Check(code == 1 && text.Contains("ALL PASSED"), $"a run that threw where nobody caught it ends with 1, its own checks all passed and 0 asked for (exit {code})");
        Check(fails.Length == 4 && In(nameof(Tick)) == 1 && In(nameof(Job)) == 1 && In(nameof(Last)) == 1,
            $"each place that threw is one FAIL line, by exception, method and file: a dozen times in _Process, once on a worker thread, once in the frame it quits, once inside the engine's code ({fails.Length}: {string.Join(" | ", fails)})");
        Check(In(nameof(Engine), "under") == 1, $"one thrown and logged inside the engine's own code names our call into it, from the engine's backtrace ({string.Join(" | ", fails)})");
        Check(text.Contains("(10 times now: an exception nobody caught: InvalidOperationException at BackstopTest.Tick"), "and it says how often, by tens");

        (code, text) = Child("--fills");
        fails = Regex.Matches(text, @"^  FAIL  (.*?)\r?$", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToArray();
        bool Full(params string[] of) => fails.Any(f => f.StartsWith("a limit of the physics is full: ") && of.Any(f.Contains));
        Check(code == 1 && text.Contains("ALL PASSED") && Full("create underlying Jolt Physics body") && Full("body pair cache") && Full("manifold cache", "contact constraint buffer") && fails.Distinct().Count() == fails.Length,
            $"a run whose physics had no room for a body, a pair or a contact ends with 1, its own checks all passed and 0 asked for, each full limit one FAIL line (exit {code}; {string.Join(" | ", fails)})");

        (code, text) = Child("--works");
        Check(code == 0 && text.Contains("the job is over") && text.Contains("the line's piece is over"),
            $"a run closed with work using the engine on other threads, asked for by nothing in its tree, waits for it to end and exits with 0 (exit {code}, 0x{code:X8}; {(text.Contains("the job is over") ? "the job over" : "the job cut off")}, {(text.Contains("the line's piece is over") ? "the line's piece over" : "the line's piece cut off")})");
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    /// <summary>The child that closes with a job on the pool and a piece on a line of its own at work with the engine's images, for longer than the rest of the way out takes.</summary>
    void Works()
    {
        static void Paint(string done)
        {
            for (var at = System.Diagnostics.Stopwatch.StartNew(); at.Elapsed.TotalSeconds < 2;)
                using (Image image = Image.CreateFromData(64, 64, false, Image.Format.Rgba8, new byte[64 * 64 * 4])) image.GenerateMipmaps();
            Console.Out.WriteLine(done);
        }
        System.Threading.Tasks.Task.Run(() => Paint("the job is over"));
        new GalHack.WorkLine("Test's line").Ask(() => Paint("the line's piece is over"));
        Wildlife.Shutdown.Quit(this, 0);
    }

    static (int Code, string Text) Child(string arg)
    {
        var said = new Godot.Collections.Array();
        int code = OS.Execute(OS.GetExecutablePath(), ["--headless", "--path", ProjectSettings.GlobalizePath("res://"), "res://tests/BackstopTest.tscn", "--", arg], said, readStderr: true);
        return (code, string.Join("", said));
    }

    /// <summary>The child whose physics is full: sixty boxes in one heap, in a world with room for forty bodies and too few pairs, then in one with room for all but their contacts.</summary>
    async void Fill()
    {
        SetProcess(false);
        foreach (var (bodies, pairs, contacts) in new[] { (40, 16, 16), (8192, 8192, 16) }) // (pairs and contacts share one store, which both limits size)
        {
            foreach (var (limit, room) in new[] { ("max_bodies", bodies), ("max_body_pairs", pairs), ("max_contact_constraints", contacts) })
                ProjectSettings.SetSetting($"physics/jolt_physics_3d/limits/{limit}", room);
            for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); // (the engine takes a changed setting up a frame later)
            var world = new GalHack.Physics.Engine.OwnWorld();
            AddChild(world);
            for (int i = 0; i < 60; i++)
            {
                var box = new RigidBody3D { Position = new Vector3(i % 3 * 0.9f, i / 9 * 0.9f, i / 3 % 3 * 0.9f) };
                box.AddChild(new CollisionShape3D { Shape = new BoxShape3D() });
                world.AddChild(box);
            }
            for (int i = 0; i < 20; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
        GD.Print("ALL PASSED");
        Backstop.Quit(this, 0);
    }

    int _frames;

    /// <summary>The child that throws: a dozen frames of it, a job on a worker thread, then its summary, its quit and one throw after.</summary>
    public override void _Process(double delta)
    {
        if (++_frames == 1) WorkerThreadPool.AddTask(Callable.From(Work));
        if (_frames <= 12) Tick();
        if (_frames == 13) Call();
        if (_frames != 30) return;
        Check(true, "a check that passes");
        GD.Print("ALL PASSED");
        Backstop.Quit(this, 0);
        Leave();
    }

    static void Tick() => throw new InvalidOperationException("planted: in _Process");
    static void Work() => Job();
    static void Job() => throw new InvalidOperationException("planted: on a worker thread");
    static void Call() => Engine();

    /// <summary>The engine's own code logs one that never passed through ours, as it does for a handle it can't free.</summary>
    static void Engine() => typeof(GodotObject).Assembly.GetType("Godot.NativeInterop.ExceptionUtils", throwOnError: true)
        .GetMethod("LogException", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, [typeof(Exception)])
        .Invoke(null, [new InvalidOperationException("planted: inside the engine's own code")]);

    static void Leave() => Last();
    static void Last() => throw new InvalidOperationException("planted: in the frame it quits");

    /// <summary>The child: a limit of 3 seconds, then a main thread that never comes back from managed code.</summary>
    static void Overrun()
    {
        Backstop.Limit(0.05);
        double sum = 0;
        for (long i = 0; ; i++) sum += Math.Sqrt(i);
    }
}
