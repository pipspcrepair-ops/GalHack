using System;
using System.Globalization;
using Godot;
using PlanetSurface.Skies;

namespace Slice.Tests;

/// <summary>Shadow settings laid over the player's, to draw one view under several (PopRoute's edges, Staging's footshadow).</summary>
static class ShadowVary
{
    /// <summary>
    /// A list such as "split=8,blur=1": filter=0-5, atlas=N, bits=16|32, blur=X, nbias=X, bias=X, pancake=X, split=M (the first split's
    /// distance, the rest growing from it by one ratio). Anything without a "=", and level=, is a name only.
    /// </summary>
    public static void Apply(Game.Game game, string variant)
    {
        DirectionalLight3D sun = game.Zone.Sky.Sun;
        foreach (string part in variant.Split(','))
        {
            string[] kv = part.Split('=');
            if (kv.Length != 2 || kv[0].Trim() == "level") continue;
            float v = float.Parse(kv[1], CultureInfo.InvariantCulture);
            switch (kv[0].Trim())
            {
                case "filter": RenderingServer.DirectionalSoftShadowFilterSetQuality((RenderingServer.ShadowQuality)(int)v); break;
                case "atlas": RenderingServer.DirectionalShadowAtlasSetSize((int)v, true); break;
                case "bits": RenderingServer.DirectionalShadowAtlasSetSize(SunShadows.For(game.Settings.Shadows).SunAtlas, v < 24f); break;
                case "blur": sun.ShadowBlur = v; break;
                case "nbias": sun.ShadowNormalBias = v; break;
                case "bias": sun.ShadowBias = v; break;
                case "pancake": sun.DirectionalShadowPancakeSize = v; break;
                case "split":
                    float far = sun.DirectionalShadowMaxDistance, ratio = MathF.Pow(far / v, sun.DirectionalShadowMode == DirectionalLight3D.ShadowMode.Parallel4Splits ? 1f / 3f : 1f);
                    (sun.DirectionalShadowSplit1, sun.DirectionalShadowSplit2, sun.DirectionalShadowSplit3) = (v / far, v * ratio / far, v * ratio * ratio / far);
                    break;
                default: throw new InvalidOperationException($"no such shadow setting: {kv[0]}");
            }
        }
    }
}
