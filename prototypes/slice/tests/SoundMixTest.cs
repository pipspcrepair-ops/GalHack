using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using GalHack.Testing;
using Godot;
using Slice.Game;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A machine too busy to let the sound mixer run for some frames never ends the game (<see cref="SoundGuard"/>): a child run plays hundreds of sounds in the round and stops
/// the mixer's own thread at any moment, again and again, while the memory freed meanwhile is given to other things. Stopped in the middle of a mix, it may hold what the main loop
/// frees at its second turn after: the main loop must wait for it before that.
/// Without the guard (--bare, by hand) the main loop goes on. And held just as it copies from what is freed (--aim with it, for Godot 4.7.2's own build), the child dies of an
/// access violation, as a gate's run did on 31 Dec 2026.
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/SoundMixTest.tscn [-Extra '--bare','--aim','--seconds=60' | '--cost']
/// </summary>
public partial class SoundMixTest : Node
{
    [DllImport("kernel32.dll")] static extern IntPtr OpenThread(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);
    [DllImport("kernel32.dll")] static extern int SuspendThread(IntPtr thread);
    [DllImport("kernel32.dll")] static extern int ResumeThread(IntPtr thread);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] static extern bool GetThreadContext(IntPtr thread, IntPtr context);

    /// <summary>
    /// --aim, by hand and for Godot 4.7.2's own build only: the mixer is held only while it copies a sound's way to its bus. In the engine's code that is StringName's copy,
    /// from <c>_mix_step</c>'s call that comes back to one place (read off the record of the crash of 31 Dec 2026).
    /// </summary>
    const long CopyFrom = 0x3ecba50, CopyTo = 0x3ecbac6, CameFrom = 0x3235e90;
    static long _base;
    static IntPtr _context;

    static bool Copying(IntPtr thread)
    {
        Marshal.WriteInt32(_context, 0x30, 0x100003);
        if (!GetThreadContext(thread, _context)) return false;
        long at = Marshal.ReadInt64(_context, 0xF8) - _base, stack = Marshal.ReadInt64(_context, 0x98);
        if (at is < CopyFrom or >= CopyTo) return at is >= CameFrom - 0x30 and < CameFrom + 0x20;
        for (int i = 0; i < 12; i++)
            if (Marshal.ReadInt64((IntPtr)(stack + 8 * i)) - _base == CameFrom) return true;
        return false;
    }

    /// <summary>The engine's own store (its malloc), where another part of the game gets what the sounds have freed.</summary>
    [DllImport("msvcrt.dll")] static extern IntPtr malloc(nuint size);
    [DllImport("msvcrt.dll")] static extern void free(IntPtr block);
    [DllImport("msvcrt.dll")] static extern IntPtr memset(IntPtr block, int to, nuint size);

    const int Sounds = 150, Plain = 100, Others = 400;

    /// <summary>In the middle of a mix this often at least.</summary>
    const int Mids = 50;

    /// <summary>A sound's way to its bus is 248 bytes: six on or off, six names, and how loud, left and right, on four channels of each. An engine built for tests adds 16.</summary>
    static readonly int[] Sizes = { 248, 264 };

    readonly List<IntPtr> _others = new();
    readonly List<AudioStreamPlayer> _plain = new();
    int _turns, _ticks, _holds, _long, _mid, _most;
    double _seconds;
    int _mids;
    bool _child, _over, _done;
    Stopwatch _clock;
    SoundGuard _guard;

    public override void _Ready()
    {
        _seconds = double.Parse(OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--seconds="))?[10..] ?? "20");
        bool bare = OS.GetCmdlineUserArgs().Contains("--bare");
        bool cost = OS.GetCmdlineUserArgs().Contains("--cost");
        SetPhysicsProcess(false);
        if (OS.GetCmdlineUserArgs().Contains("--held"))
        {
            _child = true;
            _mids = OS.GetCmdlineUserArgs().Contains("--brief") ? 0 : Mids;
            Backstop.Limit(cost ? 12 : 5);
            if (cost) Cost();
            else Held(bare);
            return;
        }
        SetProcess(false);
        Backstop.Limit(cost ? 13 : 9);
        // (A child that dies leaves no record: the newest four are kept, and are others'.)
        OS.SetEnvironment("DOTNET_DbgEnableMiniDump", "0");
        var said = new Godot.Collections.Array();
        string[] args = ["--headless", "--audio-driver", cost ? "WASAPI" : "Dummy", .. cost ? Array.Empty<string>() : ["--fixed-fps", "60"], "--path", ProjectSettings.GlobalizePath("res://"), "res://tests/SoundMixTest.tscn", "--", "--held", $"--seconds={_seconds}"];
        int times = int.Parse(OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--times="))?[8..] ?? "1");
        int code = 0;
        for (int n = 0; n < times && code == 0; n++)
        {
            said.Clear();
            code = OS.Execute(OS.GetExecutablePath(), [.. args, .. n < times - 1 ? new[] { "--brief" } : Array.Empty<string>(), .. OS.GetCmdlineUserArgs().Where(a => a is "--bare" or "--aim" or "--cost" || a.StartsWith("--seed=") || a.StartsWith("--type="))], said, readStderr: true);
            if (times > 1) GD.Print($"  (run {n + 1} of {times}: exit {code})");
        }
        string text = string.Join("", said);
        foreach (string line in text.Split('\n').Where(l => code != 0 || l.StartsWith("  (")).TakeLast(code != 0 ? 20 : 7)) GD.Print(line.TrimEnd());
        if (cost)
        {
            Check(code == 0 && text.Contains("(bare: "), $"the guard's cost is measured (exit {code}); figures above, no limit held to");
            GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
            Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
            return;
        }
        Check(code == 0 && text.Contains("the mixer was held"), $"the game goes on, whenever the mixer is held up for some frames (exit {code}, 0x{code:X8})");
        var mid = System.Text.RegularExpressions.Regex.Match(text, @"(\d+) of them in the middle of a mix, the main loop (\d+) turns on at the most");
        int holds = mid.Success ? int.Parse(mid.Groups[1].Value) : 0, turns = mid.Success ? int.Parse(mid.Groups[2].Value) : -1;
        Check(holds >= Mids && turns is 0 or 1, $"and held up in the middle of a mix, it is waited for before the second turn of the main loop, when what it may be reading is freed ({holds} times; {turns} turns on at the most)");
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    /// <summary>The child: the sounds, and the mixer's thread, which is the one that works while the main thread sleeps and stands still while that holds the sound driver's lock.</summary>
    async void Held(bool bare)
    {
        SetProcess(false);
        // Four physics ticks to a turn of the main loop, as after a slow frame: a 3D sound's way to its bus is replaced in each.
        Engine.PhysicsTicksPerSecond = 240;
        SetPhysicsProcess(true);
        AddChild(new Camera3D { Current = true });
        var data = new byte[44100];
        for (int i = 0; i < data.Length; i++) data[i] = (byte)(i * 7);
        var stream = new AudioStreamWav { Data = data, Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = 22050, LoopMode = AudioStreamWav.LoopModeEnum.Forward, LoopEnd = data.Length / 2 };
        for (int i = 0; i < Sounds; i++)
        {
            var p = new AudioStreamPlayer3D { Stream = stream, Position = new Vector3(i % 20 - 10, 1f, i / 20 - 7), VolumeDb = -40f };
            AddChild(p);
            p.Play();
        }
        for (int i = 0; i < Plain; i++)
        {
            var p = new AudioStreamPlayer { Stream = stream, VolumeDb = -40f };
            AddChild(p);
            p.Play();
            _plain.Add(p);
        }
        if (!bare) _guard = SoundGuard.Of(GetTree());
        for (int i = 0; i < 30; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        uint own = GetCurrentThreadId();
        var threads = Process.GetCurrentProcess().Threads.Cast<ProcessThread>().Select(t => (uint)t.Id).Where(t => t != own).Select(t => (Id: t, Handle: OpenThread(0x0002 | 0x0008 | 0x0040, false, t))).Where(t => t.Handle != IntPtr.Zero).ToArray();
        ulong[] Worked(int ms)
        {
            ulong Of(IntPtr h) => QueryThreadCycleTime(h, out ulong c) ? c : 0;
            ulong[] at = threads.Select(t => Of(t.Handle)).ToArray();
            Thread.Sleep(ms);
            return threads.Select((t, i) => Of(t.Handle) - at[i]).ToArray();
        }
        ulong[] free = Worked(400);
        AudioServer.Lock();
        Thread.Sleep(20);
        ulong[] locked = Worked(400);
        AudioServer.Unlock();
        int mixer = Enumerable.Range(0, threads.Length).OrderByDescending(i => (double)free[i] - locked[i]).First();
        GD.Print($"  (the mixer is thread {threads[mixer].Id}: {free[mixer] / 1e6:F1} million cycles in 400 ms, {locked[mixer] / 1e6:F1} with the driver's lock held; the most of the others' {free.Where((_, i) => i != mixer).Max() / 1e6:F1})");
        if (free[mixer] < 1_000_000 || locked[mixer] > free[mixer] / 10) { GD.Print("  (SET-UP MISS: no thread mixes)"); Wildlife.Shutdown.Quit(this, 3); return; }

        IntPtr handle = threads[mixer].Handle;
        bool aim = OS.GetCmdlineUserArgs().Contains("--aim");
        _base = Process.GetCurrentProcess().MainModule.BaseAddress.ToInt64();
        _context = (IntPtr)((Marshal.AllocHGlobal(1300).ToInt64() + 15) & ~15L);
        long looks = 0;
        _clock = Stopwatch.StartNew();
        _guard?.Reset();
        _ticks = 0;
        SetProcess(true);
        // Whether it stands in the middle of a mix: then the driver's lock isn't to be had. Another thread asks, as it would wait for good.
        using var ask = new AutoResetEvent(false);
        using var had = new AutoResetEvent(false);
        var asker = new Thread(() =>
        {
            while (ask.WaitOne() && !Volatile.Read(ref _done)) // (never gone while the holder may still wait for its answer)
            {
                AudioServer.Lock();
                AudioServer.Unlock();
                had.Set();
            }
        }) { IsBackground = true, Priority = ThreadPriority.Highest };
        asker.Start();
        var holder = new Thread(() =>
        {
            var rng = new Random(1);
            var wait = new Stopwatch();
            while (!Volatile.Read(ref _over))
            {
                double us = rng.NextDouble() * (aim ? 15 : 3000);
                wait.Restart();
                while (wait.Elapsed.TotalMicroseconds < us) Thread.SpinWait(20);
                SuspendThread(handle);
                looks++;
                if (!Copying(handle) && aim) { ResumeThread(handle); continue; } // (asked where it is, it has stopped)
                int from = Volatile.Read(ref _turns);
                ask.Set();
                bool mixing = !had.WaitOne(5);
                wait.Restart();
                while (Volatile.Read(ref _turns) < from + 5 && wait.ElapsedMilliseconds < 30) Thread.SpinWait(50);
                int on = Volatile.Read(ref _turns) - from;
                bool got = !mixing || had.WaitOne(on > 1 ? 30 : 0); // (the asker itself may only have come late to its turn on a busy machine)
                mixing = !got;
                ResumeThread(handle);
                if (on >= 5) _long++;
                if (mixing) (_mid, _most) = (_mid + 1, Math.Max(_most, on));
                if (mixing) had.WaitOne();
                _holds++;
            }
        }) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
        holder.Start();
        // (Till it has been met often enough in the middle of a mix: on a full machine that takes longer.)
        while (_clock.Elapsed.TotalSeconds < _seconds || Volatile.Read(ref _mid) < _mids && _clock.Elapsed.TotalSeconds < 90) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Volatile.Write(ref _over, true);
        holder.Join();
        Volatile.Write(ref _done, true);
        ask.Set();
        asker.Join();
        SetProcess(false);
        GD.Print($"  (the mixer was held {_holds} times in {_clock.Elapsed.TotalSeconds:F0} s, {_long} of them for five turns of the main loop, {_turns} turns in all, {(double)_ticks / Math.Max(1, _turns):F1} physics ticks to each; {looks} looks)");
        GD.Print($"  ({_mid} of them in the middle of a mix, the main loop {_most} turns on at the most)");
        if (_guard != null) GD.Print($"  (the guard waited {_guard.TotalMs / Math.Max(1, _guard.Turns):F2} ms a turn, {_guard.WorstMs:F1} at the most, the holds of up to 30 ms with it)");
        Wildlife.Shutdown.Quit(this, 0);
    }

    /// <summary>Each turn: every sound's way to its bus is replaced (a 3D one's is each tick anyway), and what was freed is given to other things.</summary>
    public override void _Process(double delta)
    {
        if (!_child) return;
        foreach (IntPtr o in _others) free(o);
        _others.Clear();
        for (int i = 0; i < Others; i++)
        {
            nuint size = (nuint)Sizes[i % Sizes.Length];
            _others.Add(memset(malloc(size), 0x41, size));
        }
        foreach (AudioStreamPlayer p in _plain) p.VolumeDb = -40f - _turns % 7;
        Volatile.Write(ref _turns, _turns + 1);
    }
}
