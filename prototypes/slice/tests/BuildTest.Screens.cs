using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Items.Production;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using Slice.Ui;
using Slice.Vessels;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// The machines' screens (owner, 12 and 17 Dec): a base's core and fabricators have none (the CORE tab runs them), and no look
/// of a fabricator draws a display. The survival constructor, set down on its own, has one on its mast: it meets none of its
/// own cabinet from where its user stands, and up close no marker and no use prompt covers it. A base's devices' own displays
/// (owner, 16 Dec: "The bars and such on units don't mean any thing right now") read what its sim does, and redraw nothing to do it.
/// </summary>
public partial class BuildTest
{
    static bool SegmentHitsBox(Vector3 a, Vector3 b, Vector3 lo, Vector3 hi)
    {
        float t0 = 0f, t1 = 1f;
        for (int i = 0; i < 3; i++)
        {
            float o = a[i], d = b[i] - a[i];
            if (MathF.Abs(d) < 1e-9f)
            {
                if (o < lo[i] || o > hi[i]) return false;
                continue;
            }
            float ta = (lo[i] - o) / d, tb = (hi[i] - o) / d;
            if (ta > tb) (ta, tb) = (tb, ta);
            t0 = MathF.Max(t0, ta);
            t1 = MathF.Min(t1, tb);
            if (t0 > t1) return false;
        }
        return true;
    }

    /// <summary>Rays from a standing user over a 9 by 9 grid of the glass, just inside its edge: how many meet something first.</summary>
    static int RaysBlocked(Transform3D glass, Vector2 size, Func<Vector3, Vector3, bool> meets, out int cast)
    {
        Vector3 normal = glass.Basis.Z.Normalized();
        Vector3 eye = glass.Origin + normal * 1.3f + Vector3.Up * 0.1f;
        int blocked = 0;
        cast = 0;
        for (int i = 0; i <= 8; i++)
            for (int j = 0; j <= 8; j++)
            {
                Vector3 at = glass * new Vector3((i / 4f - 1f) * size.X * 0.49f, (j / 4f - 1f) * size.Y * 0.49f, 0.001f);
                cast++;
                if (meets(eye, at)) blocked++;
            }
        return blocked;
    }

    /// <summary>One base with every display a look has, its figures moved: each shows its own, no chunk is redrawn for it (in a window, a picture of each in F:\Galhack test\f8b-displays).</summary>
    IEnumerable<int> DisplayChecks()
    {
        GD.Print("-- the devices' displays: each shows its structure's own figure --");
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Displays", Mode = CoreMode.Base };
        Block plate = Building.Make(s, cat.Type("iron-plated"));
        int along = 0;
        void Stand(string id, int style, int z = 0)
        {
            BlockType t = cat.Type(id);
            s.Set(new Int3(along, 1, z) - Footprint.Box(t, Orientations.Identity).min, Building.Make(s, t, null, Orientations.Identity, style));
            along += t.Size.X + 1;
        }
        foreach (var (id, style) in new[] { ("capacitor-t1", 0), ("capacitor-t1", 1), ("capacitor-t1", 2), ("generator-t1", 1), ("life-support-t1", 0), ("shield-t1", 0), ("warp-drive-t1", 0), ("fold-drive-t1", 0), ("fold-drive-t2", 0) }) Stand(id, style);
        int wide = along;
        along = 0;
        for (int i = 0; i < 4; i++) Stand("capacitor-t4", i % 3, 8);
        for (int x = -1; x <= Math.Max(wide, along); x++)
            for (int z = -3; z <= 13; z++) s.Set(new Int3(x, 0, z), plate);
        s.SetCore(new Int3(0, 1, -2), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vessel v = Vessel.SpawnBase(_game.Zone, s, (_play.FlatSpot(_game.Start, 200f, 1.4f, 0.5f, span: 26f) + Vector3.Up * 0.3f).ToNumerics(), 0f);
        foreach (var (c, _) in s.Blocks().ToList()) v.ClearGround(c);
        v.Storage.CapacitySu = 1e6;
        v.Storage.Add("warp-cell", 50);
        v.Storage.Add(v.Power.Rules.Fuels[0].Id, 50);
        Vector3 At(float x, float y, float z) => v.ToWorld(new N.Vector3(x, y, z) * s.Grid.CellSize);
        _game.Survivor.PlaceOutside(At(-1, 1.2f, -2).ToNumerics());
        bool seen = DisplayServer.GetName() != "headless";
        if (seen)
        {
            Harness.TimeOfDay(_game.Zone, 0.4);
            _game.Visor.Visible = false;
            Vector3 eye = At(wide / 2f, 5f, -15f);
            _game.FixedCamera = new Transform3D(Basis.LookingAt((At(wide / 2f, 1.5f, 0) - eye).Normalized(), Vector3.Up), eye);
        }
        void Shot(string name) { if (seen) GetViewport().GetTexture().GetImage().SavePng($"F:/Galhack test/f8b-displays/{name}.png"); }
        foreach (int x in _drive.Wait(120)) yield return x;
        int built = v.View.Rebuilt;
        var p = v.Power;
        var wrong = new List<string>();
        void Read(string when, float charge, float shield)
        {
            Readouts r = v.View.Readouts;
            float output = (float)(p.OutputMW / p.GeneratorMW);
            if (MathF.Abs(r.Output - output) > 0.02f || charge < 0.9f && output < 0.1f) wrong.Add($"{when}: the generator's bar {r.Output:P0}, its output {output:P0}");
            if (MathF.Abs(r.Charge - charge) > 0.02f || MathF.Abs(r.Shield - shield) > 0.06f || r.Low != p.Low) wrong.Add($"{when}: {r}, the bank {p.ChargeMJ:F0} of {p.CapacityMJ:F0} MJ");
        }
        foreach (float share in new[] { 1f, 0.62f, 0.03f })
        {
            (p.ChargeMJ, p.ShieldHp) = (p.CapacityMJ * share, p.ShieldMaxHp * share);
            foreach (int x in _drive.Wait(25)) yield return x;
            Read($"{share:P0}", share, share);
            Shot($"charge-{share * 100:F0}");
        }
        (p.ChargeMJ, p.ShieldHp) = (p.CapacityMJ, p.ShieldMaxHp);
        v.SetSystem(StructureBar.Shields, false);
        foreach (int x in _drive.Wait(25)) yield return x;
        string stopped = p.Engage("warp-drive", 1);
        Readouts before = v.View.Readouts;
        foreach (int x in _drive.Wait(240)) yield return x;
        Readouts during = v.View.Readouts;
        Shot("warp-spooling");
        p.Disengage();
        Check(wrong.Count == 0, $"the capacitors' bars and their red, the shield's and the generator's follow the bank, the shield and the output, full, at 62% and at 3%: {(wrong.Count == 0 ? "all" : string.Join("; ", wrong))}");
        Check(stopped == null && during.Charge < before.Charge && during.Warp is > 0.2f and < 0.8f && during.Fold == 0 && during.Shield == 0,
            $"a spooling warp drive fills its own bar, and the capacitors' fall as it draws: {stopped ?? "spooling"}, warp {during.Warp:P0}, fold {during.Fold:P0}, charge {before.Charge:P0} to {during.Charge:P0}, shields off {during.Shield:P0}");
        Check(v.View.Rebuilt == built, $"and not a chunk is redrawn for any of it ({v.View.Rebuilt - built})");
        v.PowerOn = false;
        Int3 cap = -Footprint.Box(cat.Type("capacitor-t1"), Orientations.Identity).min + Int3.UnitY;
        foreach (int x in _drive.Wait(25)) yield return x;
        Check(!v.View.Powered, "without power they are dark");
        Shot("no-power");
        v.PowerOn = true;
        p.ChargeMJ = p.CapacityMJ;
        v.Hits.Shot(cap, v.ToWorld(N.Vector3.One).ToNumerics(), N.Vector3.UnitY, s.MaxHp(s.Get(cap)) * 0.8f, DamageType.Kinetic, wear: true);
        foreach (int x in _drive.Wait(60)) yield return x;
        Check(s.Get(cap).Broken, "a capacitor shot till it breaks is broken");
        Shot("broken");
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }

    IEnumerable<int> MachineScreenChecks()
    {
        GD.Print("-- machine screens: the survival constructor's, none on a base --");
        _game.MachineScreens.Sync();
        Catalogue cat = _game.Zone.Data.Catalogue;
        var fabs = cat.Types.Where(t => t != null && Items.Machines.ForBlock(t.Id)?.Kind == MachineKind.Constructor).ToList();
        var drawing = fabs.Where(t => DeviceDetail.DisplayOn(t) != null).Select(t => t.Id).ToList();
        Check(fabs.Count > 0 && drawing.Count == 0 && _game.MachineScreens.Screens.Keys.All(d => _game.Zone.Devices.Contains(d)),
            $"none of the {fabs.Count} fabricators draws a display ({string.Join(", ", drawing)}), and every screen up is a set-down device's ({_game.MachineScreens.Screens.Count})");

        // The survival constructor and a screen near it, from where its user stands.
        Vector3 spot = Ground(_site + new Vector3(-9f, 0f, 6f));
        Device dev = Device.Place(_game.Zone, Items.Machines.Get("survival"), "survival-constructor", spot, 0.6f, Claim.Sleepers);
        _game.MachineScreens.Sync();
        foreach (int x in _drive.Wait(3)) yield return x;
        MachineScreens.Mounted m = _game.MachineScreens.Screens.TryGetValue(dev, out var mm) ? mm : null;
        if (m == null) { Check(false, "the survival constructor has a screen"); yield break; }
        var meshes = new List<(Vector3 Lo, Vector3 Hi)>();
        foreach (Node nd in dev.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (m.Holder.IsAncestorOf(nd)) continue;
            var mi = (MeshInstance3D)nd;
            Aabb a = mi.Mesh.GetAabb();
            Vector3 lo = new(float.MaxValue, float.MaxValue, float.MaxValue), hi = -lo;
            for (int k = 0; k < 8; k++)
            {
                Vector3 w = mi.GlobalTransform * (a.Position + new Vector3((k & 1) * a.Size.X, ((k >> 1) & 1) * a.Size.Y, ((k >> 2) & 1) * a.Size.Z));
                lo = lo.Min(w);
                hi = hi.Max(w);
            }
            meshes.Add((lo, hi));
        }
        Vector2 gsize = m.Screen.SizeMeters;
        Transform3D oldLocal = DiegeticUi.Screens.ScreenMount.OnFace(new Vector3(0f, 0f, -0.3f), Vector3.Forward, 0f, tipBackDegrees: 8f, rise: -0.02f);
        bool Cabinet(Vector3 a, Vector3 b) => meshes.Any(k => SegmentHitsBox(a, b, k.Lo, k.Hi));
        int deviceBefore = RaysBlocked(dev.GlobalTransform * oldLocal, gsize, Cabinet, out int deviceCast);
        int deviceAfter = RaysBlocked(m.Screen.GlobalTransform, gsize, Cabinet, out _);
        Check(deviceAfter == 0, $"the survival constructor's screen meets none of its cabinet: {deviceAfter} of {deviceCast} rays blocked ({deviceBefore} by the old height)");

        // Up close at it: markers laid over its glass, and the use prompt.
        var s = _game.Survivor;
        Vector3 normal = m.Screen.GlobalBasis.Z.Normalized();
        Vector3 stand = Ground(m.Screen.GlobalPosition + normal * 1.3f);
        s.PlaceOutside(((stand + Vector3.Up * 0.3f)).ToNumerics());
        foreach (int x in _drive.Wait(20)) yield return x;
        foreach (int x in _drive.LookAt(m.Screen.GlobalPosition, 10)) yield return x;
        Camera3D cam = _game.Camera;
        Vector3 eye = cam.GlobalPosition;
        Vector3 fwd = (m.Screen.GlobalPosition - eye).Normalized();
        Vector3 flat = new Vector3(fwd.X, 0f, fwd.Z).Normalized();
        for (int k = -3; k <= 3; k++)
        {
            Vector3 w = eye + flat.Rotated(Vector3.Up, k * 0.08f) * (30f + 6f * MathF.Abs(k));
            _game.SleepersFaction.Charts.Mark(_game.Worlds.WorldKeyOf(_game.Zone), w.X, w.Z, _game.Worlds.Made(_game.Zone));
        }
        foreach (int x in _drive.Wait(3)) yield return x;
        var win = new Vector2(1920, 1080);
        Vector2 Proj(Vector3 p)
        {
            Vector3 l = cam.GlobalTransform.AffineInverse() * p;
            Vector4 clip = Projection.CreatePerspective(cam.Fov, win.X / win.Y, cam.Near, cam.Far, false) * new Vector4(l.X, l.Y, l.Z, 1f);
            return new Vector2((clip.X / clip.W + 1f) / 2f * win.X, (1f - clip.Y / clip.W) / 2f * win.Y);
        }
        Rect2 glass = default;
        bool first = true;
        foreach (var (cx, cy) in new[] { (-1f, 1f), (1f, 1f), (1f, -1f), (-1f, -1f) })
        {
            Vector2 pp = Proj(m.Screen.GlobalTransform * new Vector3(cx * gsize.X / 2f, cy * gsize.Y / 2f, 0f));
            glass = first ? new Rect2(pp, Vector2.Zero) : glass.Expand(pp);
            first = false;
        }
        string label = "E  Open survival constructor";
        int Overlaps(out int markers)
        {
            _game.Visor.LayoutMarkers(win, 1f); // settles the hysteresis
            var placed = _game.Visor.LayoutMarkers(win, 1f);
            markers = placed.Count;
            int n = placed.Count(p => glass.Intersects(p.Icon) || p.Labelled && glass.Intersects(p.Label));
            if (glass.Intersects(_game.Visor.PromptBox(win, 1f, label))) n++;
            return n;
        }
        Visor.HoldScreensClear = false;
        int overBefore = Overlaps(out int shownBefore);
        Visor.HoldScreensClear = true;
        int overAfter = Overlaps(out int shownAfter);
        Check(overAfter == 0 && overBefore > 0, $"up close at the survival constructor no marker and no use prompt covers its glass ({glass.Size.X:F0} by {glass.Size.Y:F0} px): {overAfter} overlaps with {shownAfter} markers up, {overBefore} before ({shownBefore} up)");

        _game.Zone.Devices.Remove(dev);
        dev.QueueFree();
        _game.MachineScreens.Sync();
    }
}
