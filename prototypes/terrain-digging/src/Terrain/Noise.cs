using System;

namespace TerrainDigging.Terrain;

/// <summary>
/// Seeded value and gradient noise built only from integer hashing, +, −, × and Floor.
/// Those operations are exact IEEE on every platform .NET runs on (no transcendental
/// functions, no fused multiply-add), so every machine in a session generates the same
/// terrain bit for bit from the same seed. Godot's FastNoiseLite isn't used for the
/// same reason, and so the terrain core stays free of engine types.
/// </summary>
public static class Noise
{
    /// <summary>Maps a hash to [-1, 1).</summary>
    public static float Signed(uint h) => (h >> 8) * (2f / 16777216f) - 1f;

    /// <summary>Maps a hash to [0, 1).</summary>
    public static float Unit(uint h) => (h >> 8) * (1f / 16777216f);

    static float Quintic(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);
    static float Lerp(float a, float b, float t) => a + (b - a) * t;

    public static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>2D value noise in [-1, 1].</summary>
    public static float Value2(float x, float z, uint seed)
    {
        int x0 = (int)MathF.Floor(x), z0 = (int)MathF.Floor(z);
        float u = Quintic(x - x0), v = Quintic(z - z0);
        float a = Signed((uint)Hash.Of(seed, x0, 0, z0)), b = Signed((uint)Hash.Of(seed, x0 + 1, 0, z0));
        float c = Signed((uint)Hash.Of(seed, x0, 0, z0 + 1)), d = Signed((uint)Hash.Of(seed, x0 + 1, 0, z0 + 1));
        return Lerp(Lerp(a, b, u), Lerp(c, d, u), v);
    }

    /// <summary>Fractal 2D value noise, roughly in [-1, 1].</summary>
    public static float Fbm2(float x, float z, int octaves, uint seed)
    {
        float sum = 0f, amplitude = 1f, norm = 0f, frequency = 1f;
        for (int i = 0; i < octaves; i++)
        {
            sum += amplitude * Value2(x * frequency, z * frequency, seed + (uint)i * 1013u);
            norm += amplitude;
            amplitude *= 0.5f;
            frequency *= 2.03f;
        }
        return sum / norm;
    }

    /// <summary>3D gradient (Perlin-style) noise, roughly in [-1, 1].</summary>
    public static float Gradient3(float x, float y, float z, uint seed)
    {
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y), z0 = (int)MathF.Floor(z);
        float fx = x - x0, fy = y - y0, fz = z - z0;
        float u = Quintic(fx), v = Quintic(fy), w = Quintic(fz);

        float n000 = Grad((uint)Hash.Of(seed, x0, y0, z0), fx, fy, fz);
        float n100 = Grad((uint)Hash.Of(seed, x0 + 1, y0, z0), fx - 1f, fy, fz);
        float n010 = Grad((uint)Hash.Of(seed, x0, y0 + 1, z0), fx, fy - 1f, fz);
        float n110 = Grad((uint)Hash.Of(seed, x0 + 1, y0 + 1, z0), fx - 1f, fy - 1f, fz);
        float n001 = Grad((uint)Hash.Of(seed, x0, y0, z0 + 1), fx, fy, fz - 1f);
        float n101 = Grad((uint)Hash.Of(seed, x0 + 1, y0, z0 + 1), fx - 1f, fy, fz - 1f);
        float n011 = Grad((uint)Hash.Of(seed, x0, y0 + 1, z0 + 1), fx, fy - 1f, fz - 1f);
        float n111 = Grad((uint)Hash.Of(seed, x0 + 1, y0 + 1, z0 + 1), fx - 1f, fy - 1f, fz - 1f);

        float x00 = Lerp(n000, n100, u), x10 = Lerp(n010, n110, u);
        float x01 = Lerp(n001, n101, u), x11 = Lerp(n011, n111, u);
        return Lerp(Lerp(x00, x10, v), Lerp(x01, x11, v), w);
    }

    static float Grad(uint h, float x, float y, float z) => (h % 12u) switch
    {
        0 => x + y,
        1 => -x + y,
        2 => x - y,
        3 => -x - y,
        4 => x + z,
        5 => -x + z,
        6 => x - z,
        7 => -x - z,
        8 => y + z,
        9 => -y + z,
        10 => y - z,
        _ => -y - z,
    };
}

