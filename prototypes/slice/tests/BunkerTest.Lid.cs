using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Slice.Start;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// The cryopod's lid, in pictures (--shots=DIR --lid, in a window; owner, 18 Dec): its signs printed in its glass at a sleeper's chest,
/// seen close and side-on, lit and dark, with the sleeper seen through them; no two faces fighting, shut and open; and clips (a frame
/// every 5 ticks, in a folder each) of it swinging out and sliding round, the body easing out of it, the lid shutting after them, and
/// the body walking back in, eased to its stand, the lid shutting behind them: from a fixed eye, in first person and in third, on the
/// typical body, and from the fixed eye on the biggest and the smallest.
/// </summary>
public partial class BunkerTest
{
    static readonly bool LidOnly = Arg("lid") != null;

    IEnumerable<int> LidShots()
    {
        Directory.CreateDirectory(Pictures);
        Game.Visor.Visible = false;
        CryoPod pod = Game.PodOf(Game.Local);
        Vector3 stand = pod.Stand, up = pod.Up, ahead = (pod.Front - pod.Stand).Normalized(), across = up.Cross(ahead).Normalized();
        Vector3 chest = stand + up * 1.37f;
        IEnumerable<int> Snap(string name, Vector3 eye, Vector3 look)
        {
            Game.FixedCamera = new Transform3D(Basis.LookingAt(look - eye, up), eye);
            foreach (int x in Play.Drive.Wait(20)) yield return x;
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(Pictures, $"{name}.png"));
            GD.Print($"SHOT {name}");
        }

        // Clips: out (moving to step out opens it if shut; let go, they walk on and it shuts after them), then in (F opens it; walked
        // into, it shuts behind them). The sleeper wakes in it open (the intro skipped).
        Vector3 fixedEye = stand + up * 1.5f + ahead * 2.6f + across * 1.9f, fixedAt = stand + up * 1.0f + ahead * 0.5f;
        var typical = new GalHack.Physics.StuckShape(Slice.Player.Survivor.Height, Slice.Player.Survivor.Radius);
        var runs = new (string Name, int View, GalHack.Physics.StuckShape Shape)[]
        {
            ("fixed-typical", 0, typical), ("first-person", 1, typical), ("third-person", 2, typical),
            ("fixed-biggest", 0, new GalHack.Physics.StuckShape(global::Wildlife.Figure.HeightCap, Slice.Player.Survivor.Radius)),
            ("fixed-smallest", 0, new GalHack.Physics.StuckShape(1.05f, 0.2f)),
        };
        Slice.Player.Survivor body = Game.Local.Body;
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        bool heldAtStart = body.HeldIn != null;
        foreach (var (name, view, shape) in runs)
        {
            RespawnTest.Reshape(body, shape);
            Game.ThirdPerson = view == 2;
            Transform3D? still = view == 0 ? new Transform3D(Basis.LookingAt(fixedAt - fixedEye, up), fixedEye) : null;
            Game.FixedCamera = still;
            string dir = Path.Combine(Pictures, $"clip-{name}");
            Directory.CreateDirectory(dir);
            int frame = 0, t = 0;
            void Grab()
            {
                if (t++ % 5 == 0) GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, $"{frame++:D3}.png"));
            }
            bool Shut() => !pod.Open && Ruin.Structure.AjarAt(pod.Cell, 1f) == 0f;
            bool wasShut = Shut();

            // Out: held still a moment, then walking out of its front and on, till its lid has shut after them.
            for (int i = 0; i < 20; i++) { Grab(); yield return 0; }
            float drift = 0f, outStep = 0f;
            int letGo = -1, shutAt = -1;
            var walk = Play.Drive.WalkStraight(stand + ahead * 3.2f, 0.15f, 6 * 60).GetEnumerator();
            bool walking = true;
            for (int i = 0; i < 9 * 60 && shutAt < 0; i++)
            {
                if (letGo < 0 && body.HeldIn == null) letGo = i;
                if (walking) walking = walk.MoveNext();
                else Play.Drive.ReleaseAll();
                if (letGo >= 0 && i > letGo + 10 && Shut()) shutAt = i;
                N.Vector3 was = body.Body.Position;
                Grab();
                yield return 0;
                if (body.HeldIn != null) drift = MathF.Max(drift, N.Vector3.Distance(was, body.Body.Position));
                if (body.HeldIn != null) outStep = MathF.Max(outStep, body.HeldStep);
            }
            Play.Drive.ReleaseAll();
            for (int i = 0; i < 30; i++) { Grab(); yield return 0; }
            Check(outStep > 0.3f, $"{name}: stepping out, its legs walk ({outStep:F2} m/s at most, never a glide)");
            Check(letGo > 0 && shutAt > 0 && drift < 0.035f,
                $"{name}: stepping out of the pod{(wasShut ? ", shut, its lid swings out and slides round," : ", open,")} the body eases out (at most {drift * 1000:F0} mm a tick, 35 the most, no jump), and the lid shuts after them ({(letGo > 0 ? $"let go after {letGo / 60f:F2} s" : "never let go")}, {(shutAt > 0 ? $"shut {(shutAt - letGo) / 60f:F2} s after" : "never shut")})");

            // In: back before it, F opens it, walked into, eased to its stand, it shuts behind them.
            Game.FixedCamera = null;
            foreach (int x in Play.Drive.WalkTo(pod.Front, 0.2f, 8f, sprint: false, dig: false, hop: false)) yield return x;
            Game.FixedCamera = still;
            foreach (int x in Play.Drive.Tap(Key.F)) yield return x;
            for (int i = 0; i < 3 * 60 && !pod.Open; i++) { Grab(); yield return 0; }
            float inDrift = 0f, stepped = 0f;
            int taken = -1, shutIn = -1;
            walk = Play.Drive.WalkTo(stand, 0.05f, 4f, sprint: false, dig: false, hop: false).GetEnumerator();
            walking = true;
            for (int i = 0; i < 8 * 60 && shutIn < 0; i++)
            {
                if (taken < 0 && body.HeldIn != null) taken = i;
                if (taken < 0 && walking) walking = walk.MoveNext();
                else Play.Drive.ReleaseAll();
                if (taken >= 0 && Shut()) shutIn = i;
                N.Vector3 was = body.Body.Position;
                Grab();
                yield return 0;
                if (taken >= 0) inDrift = MathF.Max(inDrift, N.Vector3.Distance(was, body.Body.Position));
                if (taken >= 0) stepped = MathF.Max(stepped, body.HeldStep);
            }
            Play.Drive.ReleaseAll();
            for (int i = 0; i < 30; i++) { Grab(); yield return 0; }
            float off = body.WorldFeet.DistanceTo(stand);
            Vector3 look = body.WorldLook(); look -= up * look.Dot(up);
            float facing = look.Normalized().Dot(ahead);
            Check(stepped > 0.3f && facing > 0.9f && !body.Easing,
                $"{name}: stepping in, its legs walk ({stepped:F2} m/s at most, never a glide), and it turns about to face out of the pod ({Mathf.RadToDeg(MathF.Acos(Math.Clamp(facing, -1f, 1f))):F0} deg off)");
            Check(taken > 0 && shutIn > 0 && inDrift < 0.035f && off < 0.01f,
                $"{name}: walked into the open pod, the body eases to its stand (at most {inDrift * 1000:F0} mm a tick, 35 the most, {off * 1000:F0} mm off it), and the lid shuts behind them ({(taken > 0 ? $"taken after {taken / 60f:F2} s" : "never taken")}, {(shutIn > 0 ? $"shut {(shutIn - taken) / 60f:F2} s after" : "never shut")}); {frame} frames");

            if (name != "fixed-typical") continue;
            // Shut, the sleeper in it: close before it and side-on from each side, lit and dark; and no two faces fighting.
            foreach (bool dark in new[] { false, true })
            {
                Ruin.SwitchBlocks(b => b.IsLight, !dark);
                string lit = dark ? "dark" : "lit";
                foreach (int x in Snap($"lid-{lit}-front", chest + ahead * 1.15f, chest)) yield return x;
                foreach (int x in Snap($"lid-{lit}-side-on", chest + ahead * 0.75f + across * 0.85f - up * 0.1f, chest + ahead * 0.45f)) yield return x;
                foreach (int x in Snap($"lid-{lit}-other-side", chest + ahead * 0.75f - across * 0.85f - up * 0.1f, chest + ahead * 0.45f)) yield return x;
            }
            Ruin.SwitchBlocks(b => b.IsLight, true);
            Fights();
        }
        Check(heldAtStart, "the sleeper wakes held in their pod");
        RespawnTest.Reshape(body, typical);
        Game.ThirdPerson = false;
        Game.FixedCamera = null;
    }
}
