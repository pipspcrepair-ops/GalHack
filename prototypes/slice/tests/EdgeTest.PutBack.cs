using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

public partial class EdgeTest
{
    /// <summary>
    /// A piece of a wreck found in the ground is put back on it, whichever way up it lies: straight up, all of it out, and not much further. Its blocks are where they were in the ship it came off,
    /// well over that one's middle, as a broken-off piece's are.
    /// </summary>
    IEnumerable<int> PutBack()
    {
        Catalogue cat = Zone.Data.Catalogue;
        const int From = 6, Tall = 7;
        Vector3 at = Play.FlatSpot(_game.Start, 90f, Rolled.Next(6), span: 30f);
        foreach (int x in StandAt(_game, at + Vector3.Right * 24f)) yield return x;
        Playthrough.Clearing(Zone, at, 20f);
        Vessel piece = null;
        Vector3? was = null, to = null;
        float deep = 0f;
        // How far the lowest corner of what it collides with is in the ground, m; less than none, over it.
        float Into() => piece.ShapeCorners().Max(c => Zone.Grounds.Top(c.X, c.Z, at.Y + 30f) - c.Y);
        void Put(RescueInfo r)
        {
            if (piece == null || r.Body != piece.Body || to != null) return;
            (was, to, deep) = (r.From.ToGodot(), r.To.ToGodot(), Into());
        }
        Zone.Physics.Rescued += Put;
        var put = new List<string>();
        bool all = true;
        foreach (var (how, turn) in new[]
        {
            ("upright", N.Quaternion.Identity),
            ("on its head", MathX.AxisAngle(N.Vector3.UnitX, Mathf.Pi)),
            ("on its side", MathX.AxisAngle(N.Vector3.UnitZ, Mathf.Pi * 0.5f)),
            ("aslant on its head", MathX.AxisAngle(N.Vector3.Normalize(new N.Vector3(1f, 0f, 0.6f)), Mathf.Pi * 0.75f)),
        })
        {
            var s = new Structure(cat) { Name = "Piece", Mode = CoreMode.Flight };
            for (int y = From; y < From + Tall; y++) for (int x = 0; x < 2; x++) for (int z = 0; z < 2; z++) s.Set(new Int3(x, y, z), Building.Make(s, cat.Type("iron-plated")));
            s.DirtyChunks.Clear();
            (was, to, deep) = (null, null, 0f);
            piece = Vessel.Spawn(Zone, s, (at + Vector3.Up * 20f).ToNumerics(), 0f, landed: false);
            Zone.Physics.MakeWreck(piece.Body);
            for (int i = 0; i < 60 * 10 && piece.PendingShapes > 0; i++) yield return 0;
            Body b = piece.Body;
            (b.InParentRotation, b.InParentVelocity, b.InParentAngularVelocity) = (turn, N.Vector3.Zero, N.Vector3.Zero);
            b.InParentPosition += (at + Vector3.Down * 1.5f).ToNumerics() - b.WorldCenterOfMass; // STAGING: its middle a metre and a half in
            piece.Binding.Teleport();
            float before = Into();
            for (int i = 0; i < 30 && to == null; i++) yield return 0;
            float aside = to is { } t && was is { } w ? new Vector2(t.X - w.X, t.Z - w.Z).Length() : float.NaN;
            foreach (int x in Play.Drive.Wait(240)) yield return x;
            float lies = Into();
            if (FailShots != null) // (in a window: a picture of where it lies, if anything of it is to be seen)
            {
                Vector3 look = Zone.Grounds.NaturalAt(piece.Body.WorldCenterOfMass.X, piece.Body.WorldCenterOfMass.Z), eye = look + new Vector3(7f, 5f, 7f);
                _game.FixedCamera = new Transform3D(Basis.LookingAt(look - eye, Vector3.Up), eye);
                foreach (int x in Play.Drive.Wait(3)) yield return x;
                Shot($"back-{how.Replace(' ', '-')}");
                _game.FixedCamera = null;
            }
            bool ok = to != null && before > 1.5f && deep < 0f && deep > -2.5f && aside < 0.01f && lies < 0.1f;
            all &= ok;
            put.Add($"{how}: {before:F2} m in, put {(to == null ? "nowhere" : deep < 0f ? $"{-deep:F2} m over it" : $"{deep:F2} m into it")}, {aside:F2} m aside, lies {Mathf.Max(0f, lies):F2} m in{(ok ? "" : " WRONG")}");
            Zone.Remove(piece);
            piece = null;
            foreach (int x in Play.Drive.Wait(5)) yield return x;
        }
        Zone.Physics.Rescued -= Put;
        Check(all, $"a wreck's piece found in the ground is put back on it straight up, all of it out, whichever way up it lies ({string.Join("; ", put)})");
    }
}
