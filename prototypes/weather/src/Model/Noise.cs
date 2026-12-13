using System;

namespace Weather.Model;

/// <summary>Smooth hash noise, for gusts. Stateless, so any time or place can be sampled.</summary>
public static class Noise
{
    static float Signed(int i, uint seed) => Hash.Unit(seed, i) * 2f - 1f;

    /// <summary>1D value noise in [-1, 1], smooth (C1) everywhere.</summary>
    public static float Value1D(float x, uint seed)
    {
        float f = MathF.Floor(x);
        int i = (int)f;
        float t = x - f;
        t = t * t * (3f - 2f * t);
        return Signed(i, seed) + (Signed(i + 1, seed) - Signed(i, seed)) * t;
    }
}
