using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Testing;
using Godot;
using Slice.Game;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// --cost, by hand (it plays in real time and wants the machine's own sound device, silenced): what the guard costs the game with a hundred sounds more than its own, and whether the
/// sound keeps time. Turn about with the guard and without, 15 s each.
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/SoundMixTest.tscn -Extra '--cost'
/// </summary>
public partial class SoundMixTest
{
    const int More = 100;
    Game.Game _game;
    IEnumerator<int> _run;

    void Cost()
    {
        SetProcess(false);
        ProcessPhysicsPriority = 100;
        Engine.MaxFps = 60;
        // Nothing of it is heard: the last bus's sound is taken down to nothing before it goes out, and then counted.
        AudioServer.AddBusEffect(0, new AudioEffectAmplify { VolumeDb = -80f });
        _count = new AudioEffectCapture { BufferLength = 0.1f };
        AudioServer.AddBusEffect(0, _count);
        _run = Costing().GetEnumerator();
        SetPhysicsProcess(true);
    }

    AudioEffectCapture _count;

    public override void _PhysicsProcess(double delta)
    {
        _ticks++;
        if (_run == null) return;
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e) { GD.Print($"  (threw: {e})"); more = false; }
        if (more) return;
        _run = null;
        Wildlife.Shutdown.Quit(this, 0);
    }

    IEnumerable<int> Costing()
    {
        GD.Print($"  (sound driver {AudioServer.GetDriverName()}, {AudioServer.GetMixRate():F0} a second)");
        _game = new Game.Game { Interactive = false, SkipIntro = false, World = WorldChoice.Tested };
        AddChild(_game);
        var play = new Playthrough(_game);
        while (!_game.Playing) yield return 0;
        foreach (int x in play.Drive.UntilPlaying()) yield return x;
        foreach (int x in play.WakeAndLeave((_, _) => { })) yield return x;

        var data = new byte[44100];
        for (int i = 0; i < data.Length; i++) data[i] = (byte)(i * 7);
        var stream = new AudioStreamWav { Data = data, Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = 22050, LoopMode = AudioStreamWav.LoopModeEnum.Forward, LoopEnd = data.Length / 2 };
        var sounds = new List<AudioStreamPlayer3D>();
        for (int i = 0; i < More; i++)
        {
            var p = new AudioStreamPlayer3D { Stream = stream, VolumeDb = -20f };
            _game.AddChild(p);
            p.GlobalPosition = _game.Camera.GlobalPosition + new Vector3(i % 10 - 4.5f, 0f, i / 10 - 4.5f);
            p.Play();
            sounds.Add(p);
        }
        foreach (int x in play.Drive.Wait(5)) yield return x;

        SoundGuard guard = SoundGuard.Of(GetTree());
        int own = _game.FindChildren("*", "AudioStreamPlayer3D", true, false).Cast<AudioStreamPlayer3D>().Count(p => p.Playing) - sounds.Count(p => p.Playing)
            + _game.FindChildren("*", "AudioStreamPlayer", true, false).Cast<AudioStreamPlayer>().Count(p => p.Playing);
        GD.Print($"  ({sounds.Count(p => p.Playing)} sounds more, and {own} of the game's own)");
        foreach (bool with in new[] { true, false, true, false })
        {
            guard.SetProcess(with);
            foreach (int x in play.Drive.Wait(1)) yield return x;
            guard.Reset();
            var waits = new List<double>();
            var frames = new List<double>();
            long pushed = _count.GetPushedFrames() + _count.GetDiscardedFrames();
            ulong turn = Engine.GetProcessFrames();
            long at = Stopwatch.GetTimestamp(), last = at;
            while (Stopwatch.GetElapsedTime(at).TotalSeconds < 15)
            {
                yield return 0;
                if (Engine.GetProcessFrames() == turn) continue;
                turn = Engine.GetProcessFrames();
                frames.Add(Stopwatch.GetElapsedTime(last).TotalMilliseconds);
                last = Stopwatch.GetTimestamp();
                if (with) waits.Add(guard.LastMs);
            }
            double s = Stopwatch.GetElapsedTime(at).TotalSeconds;
            long mixed = _count.GetPushedFrames() + _count.GetDiscardedFrames() - pushed;
            waits.Sort();
            frames.Sort();
            string wait = with ? $"waited {waits.Average():F3} ms a frame, {waits[waits.Count / 2]:F3} the middle one, {waits[waits.Count * 99 / 100]:F3} at 99 in 100, {waits[^1]:F3} at the most" : "without the guard";
            GD.Print($"  ({(with ? "with" : "bare")}: {wait}; sound mixed for {mixed / AudioServer.GetMixRate():F2} s of {s:F2}; {frames.Count} frames, {frames.Average():F2} ms apart, {frames[^1]:F1} at the most)");
        }
        guard.SetProcess(true);
    }
}
