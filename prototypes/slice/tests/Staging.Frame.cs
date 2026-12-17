using System;
using System.Collections.Generic;
using GalHack.Physics.Engine;
using Godot;

namespace Slice.Tests;

/// <summary>
/// Framing a spot on a face for a proof shot: from a metre and a half off it (the default), or with --back=M from M metres
/// off it at a grazing angle (out along the face by a third, across it the rest, a little above), where the depth buffer
/// is coarse. --frames=N takes N frames over two seconds as the camera drifts a metre across, named NAME-f0..f(N-1).
/// </summary>
public sealed partial class Staging
{
    IEnumerable<int> FrameSpot(Vector3 at, Vector3 normal, string file)
    {
        float back = (float)Num("back", 0);
        int frames = (int)Num("frames", 1);
        Vector3 side = normal.Cross(MathF.Abs(normal.Y) > 0.9f ? Vector3.Right : Vector3.Up).Normalized();
        Vector3 eye = back <= 0f
            // From a metre and a half off the face, a little to one side and above, so a floor is seen at a slant.
            ? at + (MathF.Abs(normal.Y) > 0.9f ? normal * 0.9f + side * 1.1f : normal * 1.2f + Vector3.Up * 0.35f)
            : at + normal * (back * 0.34f) + side * (back * 0.94f) + Vector3.Up * (MathF.Abs(normal.Y) > 0.9f ? 0f : back * 0.08f);
        _game.Survivor.PlaceOutside((eye + Vector3.Down * 1.6f).ToNumerics());
        foreach (int x in _drive.Wait(90)) yield return x;
        // Until what is drawn there is in (a large place dresses a room as you come near it).
        foreach (int x in UntilQuiet(false, at, 10f)) yield return x;
        // The sleeper stands under the eye: its figure out of the shot (its helmet filled the frame's foot).
        _game.Figure.Visible = false;
        for (int k = 0; k < frames; k++)
        {
            Vector3 drift = frames > 1 ? side.Cross(normal).Normalized() * (k / (float)(frames - 1) - 0.5f) : Vector3.Zero;
            for (int i = 0; i < (frames > 1 ? 120 / frames : 20); i++) { _game.FixedCamera = new Transform3D(Basis.LookingAt(at - (eye + drift), Vector3.Up), eye + drift); yield return 0; }
            string name = frames > 1 ? System.IO.Path.ChangeExtension(file, null) + $"-f{k}.png" : file;
            foreach (int x in Shot(name)) yield return x;
        }
        _game.FixedCamera = null;
        _game.Figure.Visible = true;
    }
}
