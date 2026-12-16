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

namespace Slice.Tests;

/// <summary>
/// The machines' screens (owner, 12 Dec, T7.41): a core has none (its settings are on the CORE tab); a constructor block's
/// screen fills the window its look draws for a display, in its front face, inside the block, for every tier and style in all 24
/// turns, meets none of its own model from where its user stands, and is down while its front is covered; a look that draws no
/// window has no screen. On the base this test founded: no screen at its core, one on the front of each constructor that draws a
/// window; one walled in behind and along its flanks shows its display to the room and takes an order there by look-to-use. Then
/// the survival constructor's mast screen, and up close no marker and no use prompt covers it.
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

    /// <summary>Does a ray in the structure's frame (metres) meet a triangle it draws?</summary>
    static Func<Vector3, Vector3, bool> MeetsDrawn(Structure s)
    {
        var tris = new List<Vector3>();
        foreach (Int3 chunk in s.Chunks.Keys)
        {
            ChunkMeshData d = ChunkMesher.Build(s, chunk, colliders: false);
            foreach (MeshBuffers m in d.Own.Values.Append(d.Opaque).Append(d.Glass)) tris.AddRange(m.Indices.Select(k => m.Vertices[k]));
        }
        return (a, b) => Enumerable.Range(0, tris.Count / 3).Any(k => Geometry3D.SegmentIntersectsTriangle(a, b, tris[k * 3], tris[k * 3 + 1], tris[k * 3 + 2]).VariantType != Variant.Type.Nil);
    }

    IEnumerable<int> MachineScreenChecks()
    {
        GD.Print("-- machine screens: in the display a constructor draws on its front, none on a core --");
        Catalogue cat = _game.Zone.Data.Catalogue;
        BlockType armour = cat.Types.First(t => t != null && t.IsArmor);
        var core = new Structure(cat);
        core.Set(Int3.Zero, Building.Make(core, cat.CoreType));
        Check(cat.CoreType.Front == null && MachineScreens.ScreenOn(core, Int3.Zero) == null, "a core has no display and no screen");

        var kinds = cat.Types.Where(t => t != null && !t.IsArmor && Items.Machines.ForBlock(t.Id)?.Kind == MachineKind.Constructor).ToList();
        int cast = 0, blocked = 0, cases = 0, bare = 0;
        var wrong = new List<string>();
        foreach (var (t, style) in kinds.SelectMany(k => Enumerable.Range(0, k.StyleCount).Select(n => (k, n))))
            for (int rot = 0; rot < Orientations.Count; rot++)
            {
                var st = new Structure(cat);
                Block made = Building.Make(st, t, rot: rot, style: style);
                st.Set(Int3.Zero, made);
                // The pane its look draws for a display, its corners in the structure's frame: none, and it has no screen.
                var drawn = st.LookOf(made).Detail.Where(p => p.Display).SelectMany(p => p.Polygons).SelectMany(q => q.Points).Select(q => (st.PointOf(Int3.Zero, made, q) * st.Grid.CellSize).ToGodot()).ToList();
                if (MachineScreens.ScreenOn(st, Int3.Zero) is not var (pane, size) || t.Front is not Dir f)
                {
                    bare++;
                    if (drawn.Count > 0) wrong.Add($"{t.Id} style {style} turn {rot}: draws a window and has no screen");
                    continue;
                }
                cases++;
                if (drawn.Count == 0) wrong.Add($"{t.Id} style {style} turn {rot}: a screen, and no window drawn for it");
                // Inside its window: its corners between the front face's plane and the pane, within the block's box.
                var own = Footprint.Cells(Int3.Zero, t, rot).ToHashSet();
                float cs = st.Grid.CellSize;
                Vector3 lo = new Vector3(own.Min(c => c.X), own.Min(c => c.Y), own.Min(c => c.Z)) * cs - Vector3.One * (cs / 2f);
                Vector3 hi = new Vector3(own.Max(c => c.X), own.Max(c => c.Y), own.Max(c => c.Z)) * cs + Vector3.One * (cs / 2f);
                Dir front = Orientations.ToWorld(rot, f);
                Vector3 n = front.Normal().ToGodot();
                float plane = n.Dot(n.X + n.Y + n.Z > 0 ? hi : lo);
                foreach (var (cx, cy) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
                {
                    Vector3 c = pane * new Vector3(cx * size.X / 2f, cy * size.Y / 2f, 0f);
                    if (n.Dot(c) - plane is not (> -DeviceDetail.PaneDepth + 1e-3f and < -1e-3f) || c.X < lo.X - 1e-3f || c.Y < lo.Y - 1e-3f || c.Z < lo.Z - 1e-3f || c.X > hi.X + 1e-3f || c.Y > hi.Y + 1e-3f || c.Z > hi.Z + 1e-3f)
                        wrong.Add($"{t.Id} turn {rot}: a corner of its glass not between its front face and its pane at {c}");
                    if (!drawn.Any(q => q.DistanceTo(c - n * DeviceDetail.OnPane) < 1e-3f)) wrong.Add($"{t.Id} style {style} turn {rot}: its glass doesn't fill its window, a corner at {c}");
                }
                if (pane.Basis.Z.Normalized().Dot(n) < 0.999f) wrong.Add($"{t.Id} turn {rot}: its glass faces {pane.Basis.Z.Normalized()}, not out of its front {n}");
                blocked += RaysBlocked(pane, size, MeetsDrawn(st), out int rays);
                cast += rays;
                // Boxed in on every side but the front, it shows; a block against its front puts it down.
                foreach (Int3 c in own)
                    foreach (Dir d in Dirs.All)
                        if (d != front && !own.Contains(c + d.Vec()) && !st.Has(c + d.Vec())) st.Set(c + d.Vec(), Building.Make(st, armour));
                if (MachineScreens.FrontCovered(st, Int3.Zero)) wrong.Add($"{t.Id} turn {rot}: boxed in but for its front, its front counts as covered");
                Int3 before = own.First(c => !own.Contains(c + front.Vec())) + front.Vec();
                st.Set(before, Building.Make(st, armour));
                if (!MachineScreens.FrontCovered(st, Int3.Zero)) wrong.Add($"{t.Id} turn {rot}: a block against its front leaves it uncovered");
            }
        Check(cases > 0 && bare > 0 && wrong.Count == 0, $"every constructor block that draws a window ({kinds.Count} types in every style, {cases} cases in 24 turns) has its glass filling it, between its front face and its pane, inside the block, up when only its front is open and down when that is covered; one that draws none has no screen ({bare} cases){(wrong.Count > 0 ? ": " + string.Join("; ", wrong.Take(6)) : "")}");
        Check(cases > 0 && blocked == 0, $"and from where its user stands nothing of its own model is over the glass: {blocked} of {cast} rays blocked");

        if (_base != null)
            foreach (int x in BaseScreens()) yield return x;

        // The survival constructor and a screen near it, from where its user stands.
        Vector3 spot = Ground(_site + new Vector3(-9f, 0f, 6f));
        Device dev = Device.Place(_game.Zone, Items.Machines.Get("survival"), "survival-constructor", spot, 0.6f, Claim.Sleepers);
        _game.MachineScreens.Sync();
        foreach (int x in _drive.Wait(3)) yield return x;
        MachineScreens.Mounted m = _game.MachineScreens.Screens.TryGetValue((dev, Int3.Zero), out var mm) ? mm : null;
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

    /// <summary>SETUP SHORTCUT (printed), for --only=screens: a container and a small constructor set straight into the founded base, its storage sized to them.</summary>
    void ScreensBase()
    {
        if (_base == null) return;
        Structure s = _base.Structure;
        foreach (var (id, at) in new[] { ("container-t1", new Int3(-2, 0, 0)), ("fabricator-t1", new Int3(0, 0, 3)) })
        {
            BlockType t = s.Catalogue.Type(id);
            if (Footprint.Cells(at, t, Orientations.Identity).Any(s.Has)) continue;
            s.Set(at, Building.Make(s, t));
        }
        _base.ApplyEdits();
        _base.Storage.CapacitySu = GalHack.Items.Bridge.BuildingBridge.StorageCapacity(s);
        _game.CraftTimeScale = 40f;
        GD.Print($"  (setup shortcut: a container and a small constructor set into the base: {_base.Machines.Count} constructors, {_base.Storage.CapacitySu:F0} SU)");
    }

    /// <summary>
    /// The base this test founded: no screen at its core, nor on its small constructor, whose look draws no window; a portable
    /// fabricator, whose look draws one, walled in, shows its display to the room, and takes an order there.
    /// </summary>
    IEnumerable<int> BaseScreens()
    {
        Structure s = _base.Structure;
        Int3 cell = Staging.PortableFab(_base);
        _game.MachineScreens.Sync();
        var mine = _game.MachineScreens.Screens.Where(e => e.Key.owner == _base).ToList();
        var open = _base.Machines.Keys.Where(c => !MachineScreens.FrontCovered(s, c)).ToList();
        var windowed = open.Where(c => s.LookOf(s.Get(c)).Detail.Any(p => p.Display)).ToList();
        Check(windowed.Contains(cell) && windowed.Count < open.Count && mine.Select(e => e.Key.cell).ToHashSet().SetEquals(windowed) && !windowed.Contains(s.Core.Value),
            $"on the base: no screen at its core, one on each uncovered constructor that draws a window and none on the rest ({mine.Count} screens, {_base.Machines.Count} constructors, {open.Count} with an open front, {windowed.Count} of them windowed; at {string.Join(" ", mine.Select(e => e.Key.cell))}; core at {s.Core})");

        // SETUP SHORTCUT (printed): a wall of armour set straight into the base, behind the constructor and along its flanks.
        Constructor c = _base.Machines[cell];
        Block b = s.Get(cell);
        BlockType t = s.TypeOf(b);
        Dir front = Orientations.ToWorld(b.Rot, t.Front.Value);
        BlockType armour = s.Catalogue.Types.First(k => k != null && k.IsArmor);
        var own = Footprint.Cells(cell, t, b.Rot).ToHashSet();
        var walls = new List<Int3>();
        foreach (Int3 o in own)
            foreach (Dir d in Dirs.All.Where(d => d != front && d.Vec().Y == 0))
                if (!own.Contains(o + d.Vec()) && !s.Has(o + d.Vec()) && !walls.Contains(o + d.Vec())) walls.Add(o + d.Vec());
        GD.Print($"  (setup shortcut: {walls.Count} armour blocks set into the base behind and beside its constructor at {cell}, its front {front})");
        foreach (Int3 w in walls) s.Set(w, Building.Make(s, armour));
        _base.ApplyEdits();
        _game.MachineScreens.Sync();
        MachineScreens.Mounted m = _game.MachineScreens.Screens.TryGetValue((_base, cell), out var mm) ? mm : null;
        Vector3 room = (_base.Node.GlobalBasis * front.Normal().ToGodot()).Normalized();
        Check(m != null && m.Screen.GlobalBasis.Z.Normalized().Dot(room) > 0.99f, $"walled in behind and along its flanks, the constructor shows its display to the room ({(m == null ? "no screen" : $"facing {m.Screen.GlobalBasis.Z.Normalized()}, the room {room}")})");
        if (m == null) yield break; // (failed above: no display to order from)
        string steel = Item("steel");
        _base.Storage.TryAdd(Bill.Of(("iron-ore", 60), ("carbon-ore", 60), ("stone", 10)));
        int had = _base.Storage.Count(steel);
        foreach (int x in StandAt(m.Screen.GlobalPosition + room * 1.3f)) yield return x;
        foreach (int x in _drive.LookAt(m.Screen.GlobalPosition, 10)) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x; // seen, its panel draws
        foreach (int x in _play.ScreenClick(m, $"order:screen:{steel}:1", "screen:down")) yield return x;
        bool taken = c.Orders.Any(j => j.Item.Id == steel) || _base.Storage.Count(steel) > had;
        Check(taken, $"looking at its display, an order picked there is taken ({c.Orders.Count} orders, {c.Status}; the cursor on {(_game.MachineScreens.Pointer.Target == m.Screen ? "its glass" : _game.MachineScreens.Pointer.Target?.Name ?? "nothing")})");

        // A block against its front puts the screen down; taken away, it is back.
        Int3 shut = own.First(o => !own.Contains(o + front.Vec()) && !s.Has(o + front.Vec())) + front.Vec();
        s.Set(shut, Building.Make(s, armour));
        _base.ApplyEdits();
        _game.MachineScreens.Sync();
        bool down = !_game.MachineScreens.Screens.ContainsKey((_base, cell));
        s.Clear(shut);
        foreach (Int3 w in walls) s.Clear(w);
        _base.ApplyEdits();
        _game.MachineScreens.Sync();
        Check(down && _game.MachineScreens.Screens.ContainsKey((_base, cell)), "a block against its front puts its screen down, and taken away it is back");
        s.Clear(cell); // the base as it was, its small constructor its only one
        _base.ApplyEdits();
    }
}
