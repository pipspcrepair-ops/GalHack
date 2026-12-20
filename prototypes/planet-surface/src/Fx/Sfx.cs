using System;
using System.Collections.Generic;
using Godot;

namespace PlanetSurface.Fx;

/// <summary>
/// Ported from terrain-digging, with thunder and two weather loops added (wind, rain). Sound
/// effects synthesised in code at startup: no audio files, so nothing to license or credit. Each sound is a few lines of maths (filtered noise, decaying sines) rendered once
/// to a 16-bit clip, then played from a small pool of 3D voices with a little random pitch so
/// repeated digs never sound mechanical.
/// </summary>
public partial class Sfx : Node3D
{
    public enum Sound { Dig, Ore, Clank, Place, Boom, Ping, Thunder, Dock, Undock }

    const int Rate = 22050;
    const int Voices = 10;

    /// <summary>The clips, rendered once for every zone's effects (a world, a moon, an orbit each has its own player): sound is the same everywhere.</summary>
    static Dictionary<Sound, AudioStreamWav> _clips;
    static AudioStreamWav _windClip, _rainClip;
    readonly AudioStreamPlayer3D[] _voices = new AudioStreamPlayer3D[Voices];
    readonly RandomNumberGenerator _rng = new() { Seed = 42 };
    int _next;

    public override void _Ready()
    {
        if (_clips == null)
        {
            _windClip = Render(4f, Wind, loop: true);
            _rainClip = Render(3f, Rain, loop: true);
            _clips = new Dictionary<Sound, AudioStreamWav>
            {
                [Sound.Dig] = Render(0.18f, Dig), [Sound.Ore] = Render(0.45f, Ore), [Sound.Clank] = Render(0.3f, Clank), [Sound.Place] = Render(0.22f, Place),
                [Sound.Boom] = Render(1.1f, Boom), [Sound.Ping] = Render(0.8f, Ping), [Sound.Thunder] = Render(3.2f, Thunder),
                [Sound.Dock] = Render(0.9f, Dock), [Sound.Undock] = Render(0.7f, Undock),
            };
        }
        _wind = Loop("Wind", _windClip);
        _rain = Loop("Rain", _rainClip);
        for (int i = 0; i < Voices; i++)
        {
            _voices[i] = new AudioStreamPlayer3D { UnitSize = 6f, MaxDistance = 120f };
            AddChild(_voices[i]);
        }
    }

    AudioStreamPlayer _wind, _rain;

    /// <summary>A world not drawn isn't heard: its weather loops, flat (heard wherever they play), pause while it runs undrawn.</summary>
    public override void _Process(double delta) => _wind.StreamPaused = _rain.StreamPaused = GalHack.View.Viewer.Of(this) == null;

    AudioStreamPlayer Loop(string name, AudioStreamWav clip)
    {
        var player = new AudioStreamPlayer { Name = name, Stream = clip, VolumeDb = -80f, Autoplay = true };
        AddChild(player);
        return player;
    }

    /// <summary>Sets the weather loops: wind by speed (m/s) and rain by intensity (0-1); a little shelter (crouching, caves) muffles both.</summary>
    public void SetWeather(float windSpeed, float rain, float shelter)
    {
        float wind = Mathf.Clamp(windSpeed / 30f, 0f, 1f) * (1f - shelter * 0.6f);
        _wind.VolumeDb = wind < 0.02f ? -80f : Mathf.LinearToDb(wind) - 8f;
        _wind.PitchScale = 0.8f + wind * 0.5f;
        float r = Mathf.Clamp(rain, 0f, 1f) * (1f - shelter * 0.5f);
        _rain.VolumeDb = r < 0.02f ? -80f : Mathf.LinearToDb(r) - 10f;
    }

    /// <summary>Sets the weather loops from loudness already worked out for where you stand: wind 0 to 1.3, rain 0 to 1.</summary>
    public void SetLevels(float wind, float rain)
    {
        _wind.VolumeDb = wind < 0.02f ? -80f : Mathf.LinearToDb(wind) - 8f;
        _wind.PitchScale = 0.8f + Mathf.Min(wind, 1f) * 0.5f;
        _rain.VolumeDb = rain < 0.02f ? -80f : Mathf.LinearToDb(rain) - 10f;
    }

    /// <summary>The weather loops' volume now, dB (-80 is silent): tests measure indoors and out.</summary>
    public float WindDb => _wind.VolumeDb;
    public float RainDb => _rain.VolumeDb;

    /// <summary>How often each sound has played (tests).</summary>
    public readonly int[] Played = new int[Enum.GetValues<Sound>().Length];

    public void Play(Sound sound, Vector3 at, float pitch = 1f, float volumeDb = 0f)
    {
        Played[(int)sound]++;
        AudioStreamPlayer3D voice = _voices[_next];
        _next = (_next + 1) % Voices;
        voice.Stream = _clips[sound];
        voice.GlobalPosition = at;
        voice.PitchScale = pitch * _rng.RandfRange(0.92f, 1.08f);
        voice.VolumeDb = volumeDb;
        voice.Play();
    }

    /// <summary>A sound's clip.</summary>
    public AudioStreamWav Clip(Sound sound) => _clips[sound];

    /// <summary>Peak and RMS level of each clip (0..1), so tests can catch a silent or clipping sound.</summary>
    public IEnumerable<(Sound sound, float peak, float rms, int clipped)> Levels()
    {
        foreach ((Sound sound, AudioStreamWav clip) in _clips)
        {
            byte[] data = clip.Data;
            float peak = 0f;
            double sum = 0;
            int clipped = 0;
            for (int i = 0; i + 1 < data.Length; i += 2)
            {
                float s = Math.Abs((short)(data[i] | (data[i + 1] << 8)) / 32000f);
                peak = Math.Max(peak, s);
                sum += s * s;
                if (s >= 0.999f) clipped++;
            }
            yield return (sound, peak, (float)Math.Sqrt(sum / (data.Length / 2)), clipped);
        }
    }

    // ---- Synthesis --------------------------------------------------------------------

    /// <summary>
    /// Renders a clip and scales it to a fixed peak, so every sound sits at a known level
    /// (loudness is set per play) and none of them can clip.
    /// </summary>
    static AudioStreamWav Render(float seconds, Func<float, Noise, float> sample, bool loop = false)
    {
        const float Peak = 0.85f;
        int count = (int)(seconds * Rate);
        var samples = new float[count];
        var noise = new Noise(1977);
        float loudest = 1e-6f;
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / Rate;
            // A 5 ms fade at each end so no clip starts or stops with a click.
            float edge = loop ? 1f : Mathf.Min(1f, Mathf.Min(t, seconds - t) / 0.005f);
            samples[i] = sample(t, noise) * edge;
            loudest = Mathf.Max(loudest, Mathf.Abs(samples[i]));
        }

        var data = new byte[count * 2];
        float gain = Peak / loudest * 32000f;
        for (int i = 0; i < count; i++)
        {
            short s = (short)(samples[i] * gain);
            data[i * 2] = (byte)(s & 0xFF);
            data[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }
        var wav = new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Stereo = false, Data = data };
        if (loop)
        {
            wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
            wav.LoopBegin = 0;
            wav.LoopEnd = count;
        }
        return wav;
    }

    /// <summary>A crunchy thud: low-passed noise over a short low sine.</summary>
    static float Dig(float t, Noise n) =>
        n.LowPass(0.18f) * 2.6f * Mathf.Exp(-t * 28f) + Mathf.Sin(Mathf.Tau * 85f * t) * 0.6f * Mathf.Exp(-t * 22f);

    /// <summary>A bright two-note crystal chime.</summary>
    static float Ore(float t, Noise n) =>
        (Mathf.Sin(Mathf.Tau * 1318.5f * t) * 0.35f + Mathf.Sin(Mathf.Tau * 1975.5f * t) * 0.25f * Mathf.Clamp((t - 0.06f) * 60f, 0f, 1f))
        * Mathf.Exp(-t * 7f);

    /// <summary>Metal on stone: inharmonic partials and a click. Says "this won't cut".</summary>
    static float Clank(float t, Noise n) =>
        (Mathf.Sin(Mathf.Tau * 523f * t) * 0.3f + Mathf.Sin(Mathf.Tau * 1307f * t) * 0.25f
         + Mathf.Sin(Mathf.Tau * 2213f * t) * 0.18f + Mathf.Sin(Mathf.Tau * 3407f * t) * 0.12f) * Mathf.Exp(-t * 16f)
        + n.White() * 0.5f * Mathf.Exp(-t * 120f);

    /// <summary>A solid, wooden-ish knock for a block settling into place.</summary>
    static float Place(float t, Noise n) =>
        Mathf.Sin(Mathf.Tau * (150f - 60f * t) * t) * 0.8f * Mathf.Exp(-t * 18f) + n.LowPass(0.3f) * 0.3f * Mathf.Exp(-t * 40f);

    /// <summary>A crash or liftoff: a long rumble with a deep sine underneath.</summary>
    static float Boom(float t, Noise n) =>
        n.LowPass(0.04f + 0.1f * Mathf.Exp(-t * 6f)) * 5f * Mathf.Exp(-t * 3.2f)
        + Mathf.Sin(Mathf.Tau * 42f * t) * 0.7f * Mathf.Exp(-t * 4f);

    /// <summary>The detector: a rising sweep with a shimmer.</summary>
    static float Ping(float t, Noise n) =>
        Mathf.Sin(Mathf.Tau * (880f * t + 500f * t * t)) * (0.4f + 0.1f * Mathf.Sin(Mathf.Tau * 14f * t)) * Mathf.Exp(-t * 4.5f);

    /// <summary>Thunder: a sharp crack, then a long rolling rumble.</summary>
    static float Thunder(float t, Noise n) =>
        n.White() * 0.9f * Mathf.Exp(-t * 30f)
        + n.LowPass(0.02f + 0.05f * Mathf.Exp(-t * 2f)) * 7f * Mathf.Exp(-t * 1.1f) * (0.7f + 0.3f * Mathf.Sin(Mathf.Tau * 1.3f * t));

    /// <summary>A craft's clamps taking hold: a heavy thud through the deck, the hull's low ring, and the latch shutting a moment after.</summary>
    static float Dock(float t, Noise n)
    {
        float latch = t - 0.17f;
        return Mathf.Sin(Mathf.Tau * (70f - 30f * Mathf.Min(t, 0.5f)) * t) * 0.9f * Mathf.Exp(-t * 11f) + n.LowPass(0.2f) * 1.1f * Mathf.Exp(-t * 34f)
            + (Mathf.Sin(Mathf.Tau * 187f * t) * 0.22f + Mathf.Sin(Mathf.Tau * 311f * t) * 0.14f + Mathf.Sin(Mathf.Tau * 468f * t) * 0.08f) * Mathf.Exp(-t * 6.5f)
            + (latch < 0f ? 0f : (Mathf.Sin(Mathf.Tau * 415f * latch) * 0.3f + Mathf.Sin(Mathf.Tau * 1130f * latch) * 0.16f) * Mathf.Exp(-latch * 30f) + n.White() * 0.3f * Mathf.Exp(-latch * 130f));
    }

    /// <summary>The clamps letting go: the latch springs open, then a breath of pressure let out.</summary>
    static float Undock(float t, Noise n)
    {
        float breath = t - 0.05f;
        return (Mathf.Sin(Mathf.Tau * 360f * t) * 0.35f + Mathf.Sin(Mathf.Tau * 905f * t) * 0.18f) * Mathf.Exp(-t * 26f) + Mathf.Sin(Mathf.Tau * 95f * t) * 0.5f * Mathf.Exp(-t * 18f)
            + (breath < 0f ? 0f : (n.White() * 0.2f + n.LowPass(0.35f) * 0.35f) * Mathf.Clamp(breath * 30f, 0f, 1f) * Mathf.Exp(-breath * 6f));
    }

    /// <summary>Wind: low-passed noise with slow swells. Loops: the swell is a whole number of cycles.</summary>
    static float Wind(float t, Noise n) => n.LowPass(0.03f) * 4f * (0.7f + 0.3f * Mathf.Sin(Mathf.Tau * 0.5f * t));

    /// <summary>Rain: bright hiss with a soft patter.</summary>
    static float Rain(float t, Noise n) => n.White() * 0.25f + n.LowPass(0.4f) * 0.4f;

    /// <summary>Deterministic white noise with a one-pole low-pass, for the noisy parts.</summary>
    sealed class Noise
    {
        ulong _state;
        float _low;

        public Noise(uint seed) => _state = seed;

        public float White() => Rng.Float(ref _state) * 2f - 1f;

        public float LowPass(float amount)
        {
            _low += (White() - _low) * amount;
            return _low;
        }
    }
}
