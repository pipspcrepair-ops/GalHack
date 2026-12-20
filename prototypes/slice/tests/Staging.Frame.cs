using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Geometry;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;

namespace Slice.Tests;

/// <summary>
/// Framing a spot on a face for a proof shot: from a metre and a half off it (the default), or with --back=M from M metres
/// off it at a grazing angle (out along the face by a third, across it the rest, a little above), where the depth buffer
/// is coarse. --frames=N takes N frames over two seconds as the camera drifts a metre across, named NAME-f0..f(N-1).
/// </summary>
public sealed partial class Staging
{
    IEnumerable<int> FrameSpot(Vector3 at, Vector3[] patch, Vector3 normal, float width, string file)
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
        // The sleeper stands under the eye: its figure out of the shot, by its parts (the game shows the figure itself again every frame).
        Node3D[] figure = _game.Figure.GetChildren().OfType<Node3D>().Where(n => n.Visible).ToArray();
        foreach (Node3D part in figure) part.Visible = false;
        float lit = _game.Torch.LightEnergy;
        (_game.Torch.Visible, _game.Torch.LightEnergy) = (true, lit * 0.1f); // (most of a place's rooms are dark; at arm's length its full light whites out what it falls on)
        int clear = 1;
        if (back <= 0f) (eye, clear) = Unhidden(at, patch, normal, side, eye, width);
        for (int k = 0; k < frames && clear > 0; k++)
        {
            Vector3 drift = frames > 1 ? side.Cross(normal).Normalized() * (k / (float)(frames - 1) - 0.5f) : Vector3.Zero;
            for (int i = 0; i < (frames > 1 ? 120 / frames : 20); i++) { _game.FixedCamera = new Transform3D(Basis.LookingAt(at - (eye + drift), Vector3.Up), eye + drift); yield return 0; }
            string name = frames > 1 ? System.IO.Path.ChangeExtension(file, null) + $"-f{k}.png" : file;
            foreach (int x in Shot(name)) yield return x;
        }
        _game.FixedCamera = null;
        (_game.Torch.Visible, _game.Torch.LightEnergy) = (false, lit);
        foreach (Node3D part in figure.Where(GodotObject.IsInstanceValid)) part.Visible = true;
    }

    /// <summary>
    /// Where to see a spot on a face from: as given if nothing drawn stands between, else the next that is clear, tilted round the
    /// face's front and then nearer to it; the clearest if none is, and how much of it shows from there (its middle and each of its
    /// corners, a little in): nothing, and no one can stand where it does. A sliver is seen from near, where it is a few pixels wide.
    /// </summary>
    (Vector3 Eye, int Clear) Unhidden(Vector3 at, Vector3[] patch, Vector3 normal, Vector3 side, Vector3 given, float width)
    {
        var drawn = new CoplanarScene();
        drawn.Gather(_game, at, given, 2f);
        Vector3 up = side.Cross(normal).Normalized();
        Vector3[] spots = patch.Select(c => at.Lerp(c, 0.9f)).Prepend(at).ToArray();
        bool Open(Vector3 eye, Vector3 spot)
        {
            Vector3 to = spot + normal * 0.01f;
            return !drawn.Faces.Any(f => Geometry3D.SegmentIntersectsTriangle(eye, to, at + f.A.ToGodot(), at + f.B.ToGodot(), at + f.C.ToGodot()).VariantType != Variant.Type.Nil);
        }
        int Seen(Vector3 eye) => spots.Count(s => Open(eye, s));
        float most = width / Coplanar.Pixel / 4f;
        var from = new List<Vector3>();
        if (most >= 1.25f) from.Add(given);
        foreach (float away in new[] { 1.25f, 0.8f, 0.5f, 0.3f }.Where(d => d <= MathF.Max(most, 0.3f)))
            foreach (var (s, u) in new[] { (0f, 0.3f), (0.6f, 0.3f), (-0.6f, 0.3f), (0f, -0.5f), (1.4f, 0.3f), (-1.4f, 0.3f), (0f, 1.4f) })
                from.Add(at + (normal + side * s + up * u).Normalized() * away);
        Vector3 best = given;
        int clear = -1;
        foreach (Vector3 eye in from)
        {
            int seen = Seen(eye);
            if (seen > clear) (best, clear) = (eye, seen);
            if (seen == spots.Length) break;
        }
        GD.Print(clear > 0 ? $"  (framed from {best.DistanceTo(at):F2} m off, {clear} of its {spots.Length} points clear)"
            : $"  (hidden: other faces stand before all {spots.Length} points of it from each of {from.Count} places round it, {from.Max(e => e.DistanceTo(at)):F2} m off and nearer; no picture)");
        return (best, clear);
    }
}
