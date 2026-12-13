#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;

// The generator never touches Godot: everything under src/Gen is plain C#, so it can run in a
// server, a tool or a unit test, and the same seed gives the same place on every machine.
namespace PoiGenerator.Gen;

/// <summary>A cell on the block grid. One cell is one metre. +X east, +Y up, +Z south.</summary>
public readonly record struct Int3(int X, int Y, int Z)
{
    public static readonly Int3 Zero = new(0, 0, 0);
    public static readonly Int3 Up = new(0, 1, 0);
    public static readonly Int3 Down = new(0, -1, 0);

    public static Int3 operator +(Int3 a, Int3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Int3 operator -(Int3 a, Int3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Int3 operator *(Int3 a, int k) => new(a.X * k, a.Y * k, a.Z * k);
    public static Int3 Min(Int3 a, Int3 b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));
    public static Int3 Max(Int3 a, Int3 b) => new(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));

    public int Manhattan(Int3 o) => Math.Abs(X - o.X) + Math.Abs(Y - o.Y) + Math.Abs(Z - o.Z);
    public float FlatDistance(Int3 o) => MathF.Sqrt((X - o.X) * (X - o.X) + (Z - o.Z) * (Z - o.Z));
    public override string ToString() => $"({X},{Y},{Z})";
}

/// <summary>Grid directions. North is -Z, which is Godot's forward.</summary>
public enum Dir : byte { North, East, South, West, Up, Down }

public static class Dirs
{
    public static readonly Dir[] Horizontal = { Dir.North, Dir.East, Dir.South, Dir.West };
    public static readonly Dir[] All = { Dir.North, Dir.East, Dir.South, Dir.West, Dir.Up, Dir.Down };

    public static Int3 Vec(this Dir d) => d switch
    {
        Dir.North => new Int3(0, 0, -1),
        Dir.East => new Int3(1, 0, 0),
        Dir.South => new Int3(0, 0, 1),
        Dir.West => new Int3(-1, 0, 0),
        Dir.Up => Int3.Up,
        _ => Int3.Down,
    };

    public static Dir Opposite(this Dir d) => d switch
    {
        Dir.North => Dir.South,
        Dir.South => Dir.North,
        Dir.East => Dir.West,
        Dir.West => Dir.East,
        Dir.Up => Dir.Down,
        _ => Dir.Up,
    };

    /// <summary>Turns a horizontal direction clockwise (seen from above) by quarter turns.</summary>
    public static Dir RotateCw(this Dir d, int quarterTurns)
    {
        if (d is Dir.Up or Dir.Down) return d;
        return (Dir)(((int)d + quarterTurns % 4 + 4) % 4);
    }

    public static bool IsHorizontal(this Dir d) => d <= Dir.West;
}

/// <summary>An sRGB colour, 8 bits a channel. Kits author colours as hex.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb Parse(string hex)
    {
        hex = hex.TrimStart('#');
        if (hex.Length != 6) throw new FormatException($"colour '{hex}' is not 6 hex digits");
        uint v = uint.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    public Rgb Scale(float k) => new(Clamp(R * k), Clamp(G * k), Clamp(B * k));

    public Rgb Lerp(Rgb o, float t) =>
        new(Clamp(R + (o.R - R) * t), Clamp(G + (o.G - G) * t), Clamp(B + (o.B - B) * t));

    static byte Clamp(float v) => (byte)Math.Clamp((int)MathF.Round(v), 0, 255);
    public override string ToString() => $"{R:x2}{G:x2}{B:x2}";
}

/// <summary>Accumulates time per named phase, for the performance test. Cheap enough to leave in.</summary>
public static class Prof
{
    public static readonly Dictionary<string, long> Ticks = new();

    public readonly struct Scope : IDisposable
    {
        readonly string _name;
        readonly long _start;

        public Scope(string name)
        {
            _name = name;
            _start = System.Diagnostics.Stopwatch.GetTimestamp();
        }

        public void Dispose()
        {
            long t = System.Diagnostics.Stopwatch.GetTimestamp() - _start;
            lock (Ticks) Ticks[_name] = Ticks.TryGetValue(_name, out long old) ? old + t : t; // places are built on workers too
        }
    }

    public static Scope Time(string name) => new(name);
    public static double Ms(long ticks) => ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
}

