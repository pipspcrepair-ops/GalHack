using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Vessels;
using N = System.Numerics;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>
/// "displays": the live displays (T7.40) hung in a ship from a blueprint, where the owner agreed them, each from the eye of whoever reads it there, then square on
/// showing what it was drawn with, to hold beside its drawing (--file=FILE.gbp --dir=DIR). Pictures only.
/// </summary>
public partial class Staging
{
    IEnumerable<int> DisplaysView()
    {
        string dir = _args["dir"];
        System.IO.Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1920, 1080));
        var zone = _game.Zone;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Wildlife.Frozen = true;
        Structure s = GalHack.Structures.Blueprint.Load(System.IO.File.ReadAllText(_args["file"]), zone.Data.Catalogue, out List<string> errors);
        if (s == null || errors.Count > 0) throw new InvalidOperationException($"SET-UP MISS: {string.Join("; ", errors.Take(5))}");
        s.Mode = CoreMode.Base;
        var hung = new List<(string Name, Int3 At, Dir Front)>();
        foreach (var (kind, low, front) in new[]
        {
            ("flight", new Int3(11, 14, -26), Dir.NegZ), ("air", new Int3(25, 3, -5), Dir.PosZ), ("air", new Int3(19, 3, -6), Dir.NegX), ("power", new Int3(-7, 3, 2), Dir.PosZ), ("bay", new Int3(18, 3, -9), Dir.NegZ),
            ("ship", new Int3(3, 14, -27), Dir.NegZ), ("ship", new Int3(-24, 8, -5), Dir.NegZ),
        })
        {
            BlockType t = s.Catalogue.Type("display-" + kind);
            var (at, block) = LivingTest.At(s, t, low, LivingTest.Facing(front));
            foreach (Int3 c in Footprint.Cells(at, t, block.Rot).ToList()) if (s.TryGetBlock(c, out _, out Block b) && s.TypeOf(b).Function == "screen") s.Clear(c);
            PlaceError why = Building.Place(s, at, block, GalHack.Claims.Claim.None);
            if (why != PlaceError.None) throw new InvalidOperationException($"SET-UP MISS: a {kind} display at {low}: {why}");
            hung.Add((kind, low, front));
        }
        // The cabins' desk screens in the ship's own style.
        foreach (Int3 c in new[] { new Int3(25, 7, -23), new Int3(25, 7, -12) })
            if (s.TryGetBlock(c, out Int3 a, out Block b) && s.TypeOf(b).Id == "screen") { s.Clear(a); s.Set(a, Building.Make(s, s.TypeOf(b), rot: b.Rot, style: 1)); }
        var outs = Backs.Of(s).Where(o => o.Type.Function.StartsWith("display-") || o.Type.Function == "screen").ToList();
        if (outs.Count > 0) throw new InvalidOperationException($"SET-UP MISS: a back to no wall: {string.Join("; ", outs)}");
        Vector3 spot = Play.FlatSpot(_game.Start, 120f, span: 80f);
        Playthrough.Clearing(zone, spot, 70f);
        Vessel v = Vessel.SpawnBase(zone, s, (spot + Vector3.Up * (1f - s.Bounds().min.Y * s.Grid.CellSize)).ToNumerics(), 0f);
        v.Power.ChargeMJ = v.Power.CapacityMJ * 0.74;
        Vector3 At(Vector3 p) => v.ToWorld(p.ToNumerics());
        _game.Survivor.PlaceAboard(v, new N.Vector3(8f, 12.55f, -22f));
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        for (int i = 0; i < 1800 && (v.PendingShapes > 0 || v.View.Waiting > 0); i++) yield return 0;
        Harness.TimeOfDay(zone, HighSun(_game, highest: false));
        _game.Visor.Visible = false;
        IEnumerable<int> From(string name, Vector3 eye, Vector3 to)
        {
            _game.FixedCamera = new Transform3D(Basis.LookingAt((At(to) - At(eye)).Normalized(), Vector3.Up), At(eye));
            foreach (int x in _drive.Wait(90)) yield return x;
            foreach (int x in Shot($"{dir}/{name}.png")) yield return x;
        }
        foreach (int x in DiagramViews(v, From)) yield return x;
        if (_args.TryGetValue("only", out string only) && only == "ship") { _game.FixedCamera = null; zone.Remove(v); yield break; }
        foreach (var (name, eye, to) in new[]
        {
            ("bridge", new Vector3(8.2f, 14.6f, -32.6f), new Vector3(8f, 14f, -26f)), ("table", new Vector3(7.4f, 14.1f, -29.2f), new Vector3(11.2f, 13.9f, -25.5f)),
            ("airlock", new Vector3(22.2f, 3.1f, -4.1f), new Vector3(26.2f, 2.9f, -5.1f)), ("hall", new Vector3(14.6f, 3.1f, -4.9f), new Vector3(20f, 2.9f, -5.6f)),
            ("reactor", new Vector3(-5.6f, 3.1f, 6.2f), new Vector3(-6.6f, 2.9f, 1.5f)), ("bay", new Vector3(15.6f, 3.1f, -13.6f), new Vector3(17.6f, 2.9f, -8.5f)),
            ("cabin", new Vector3(23.6f, 8.1f, -15.2f), new Vector3(25f, 7.6f, -17f)), ("desk", new Vector3(23.6f, 8.1f, -21.2f), new Vector3(25f, 7.9f, -23f)),
        }) foreach (int x in From(name, eye, to)) yield return x;
        foreach (var (anchor, d) in v.View.Displays) GD.Print($"  {d.Pane.Shows.Name} at {anchor}: {string.Join(", ", d.Pane.Shows.Reads.Select(f => $"{f} {d.Shown[(int)f]:F3}"))}");
        // The bay with its field down.
        if (s.Fields.Count > 0)
        {
            ForceFields.Hit(v, s.Fields[0], s.Fields[0].Strength + 100f);
            foreach (int x in From("field-down", new Vector3(15.6f, 3.1f, -13.6f), new Vector3(17.6f, 2.9f, -8.5f))) yield return x;
        }
        // Square on, a metre and a quarter off, as each was drawn.
        foreach (var (_, d) in v.View.Displays) d.Node.SetInstanceShaderParameter("live", 0f);
        foreach (var (name, low, front) in hung.DistinctBy(h => h.Name))
        {
            DisplayPane pane = v.View.Displays.Where(d => d.Display.Pane.Shows.Name == name).Select(d => d.Display.Pane).OrderBy(p => p.Middle.DistanceTo(new Vector3(low.X, low.Y, low.Z))).First();
            foreach (int x in From("drawn-" + name, pane.Middle + pane.Frame.Basis.Z * 1.25f, pane.Middle)) yield return x;
        }
        _game.FixedCamera = null;
        zone.Remove(v);
    }

    /// <summary>The ship's own diagram on the bridge and in the lounge, near and from the doorway: whole; hit in the cut, on a side pod and on a low deck; and mended (what was shot away set back up).</summary>
    IEnumerable<int> DiagramViews(Vessel v, Func<string, Vector3, Vector3, IEnumerable<int>> from)
    {
        Structure s = v.Structure;
        (string, Vector3, Vector3)[] near = { ("bridge-near", new(5.2f, 14.6f, -29.6f), new(4f, 14f, -26.5f)), ("lounge-near", new(-23f, 8.6f, -8.2f), new(-23f, 8f, -5f)) },
            far = { ("bridge", new(8.2f, 14.6f, -32.6f), new(8f, 14f, -26f)), ("bridge-door", new(7f, 14.6f, -28.4f), new(4f, 14f, -26.6f)), ("lounge", new(-24.4f, 8.6f, -10.6f), new(-23.2f, 7.9f, -4.5f)), ("lounge-door", new(-21.8f, 8.6f, -7.4f), new(-23.2f, 8f, -4.6f)) };
        IEnumerable<int> Look(string state, IEnumerable<(string, Vector3, Vector3)> eyes)
        {
            foreach (var (name, eye, to) in eyes) foreach (int x in from($"{name}-{state}", eye, to)) yield return x;
            var d = v.View.Diagram;
            GD.Print($"  {state}: cut at {d.Shown.Cut}, {d.Shown.Side.Lost.Count(l => l > 0)} and {d.Shown.Above.Lost.Count(l => l > 0)} cells red, up to date {d.UpToDate}, its blocks at {d.Health.Hp / d.Health.MaxHp:P1}; {d.Work}");
        }
        foreach (int x in Look("whole", near.Concat(far))) yield return x;
        int plane = v.View.Diagram.Shown.Cut.Plane;
        var hull = s.Blocks().Where(b => s.TypeOf(b.block).IsArmor).Select(b => b.pos).ToList();
        int top = hull.Where(p => p.X == plane && p.Z < -30).Max(p => p.Y);
        Int3[] struck = { hull.Where(p => p.X == plane && p.Y == top).MinBy(p => p.Z), hull.MaxBy(p => (p.X, p.Z)), hull.Where(p => p.X < plane - 12).MinBy(p => (p.Y, Math.Abs(p.Z))) };
        foreach (Int3 at in struck)
            foreach (Int3 p in hull.Where(p => (p - at) is var d && d.X * d.X + d.Y * d.Y + d.Z * d.Z <= 10))
            {
                Int3 d = p - at;
                float share = d.X * d.X + d.Y * d.Y + d.Z * d.Z is var r && r <= 1 && at == struck[0] ? 3f : 0.85f - 0.06f * r;
                v.Hits.Shot(p, v.ToWorld(StructureBridge.CellCenter(s, p)).ToNumerics(), N.Vector3.UnitY, s.MaxHp(s.Get(p)) * share, DamageType.Kinetic, wear: true);
            }
        foreach (int x in _drive.Wait(60)) yield return x;
        GD.Print($"  hit at {string.Join(", ", struck)}: {v.Hits.Fallen.Count} blocks gone");
        foreach (int x in Look("hit", near.Concat(far))) yield return x;
        foreach (var (at, b) in v.Hits.Fallen.ToList()) _game.Builder.Restore(v, at, b, s.MaxHp(b));
        v.Hits.Fallen.Clear();
        foreach (Int3 p in hull) if (s.TryGet(p, out Block b) && b.Hp < s.MaxHp(b)) v.Hits.Heal(p, s.MaxHp(b));
        foreach (int x in _drive.Wait(60)) yield return x;
        foreach (int x in Look("mended", near)) yield return x;
    }

    /// <summary>
    /// "cupboard": the cupboard with the craft it stands in on its glass (--file=FILE.gbp --dir=DIR), whole, with its port edge shot, and with its bank nearly empty: the nearest the file has, or, where it has none, one stood in
    /// the first room with a wall for its back; --file=thinnest: the thinnest of twelve hulls the game rolls, one in a room on its roof. From three metres, near, and from each eye in --eyes=name:x,y,z>x,y,z_... (the file's cells); --only=whole leaves the shot out. Pictures only.
    /// </summary>
    IEnumerable<int> CupboardView()
    {
        string dir = _args["dir"];
        System.IO.Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1920, 1080));
        var zone = _game.Zone;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Wildlife.Frozen = true;
        Structure s;
        Int3 roof = default;
        if (_args["file"] == "thinnest")
        {
            static float Thin(Structure q) { var (a, z) = q.Bounds(); return (z.Z - a.Z + 1f) / (z.X - a.X + 1f); }
            s = DisplayTest.Hulls(zone.Data.Catalogue, GalHack.Testing.Rolls.Of(nameof(CupboardView))).MaxBy(Thin);
            roof = DisplayTest.Roof(s);
            DisplayTest.StandCupboard(s, roof + new Int3(3, 1, 4), Dir.NegZ);
        }
        else
        {
            s = GalHack.Structures.Blueprint.Load(System.IO.File.ReadAllText(_args["file"]), zone.Data.Catalogue, out List<string> errors);
            if (s == null || errors.Count > 0) throw new InvalidOperationException($"SET-UP MISS: {string.Join("; ", errors.Take(5))}");
            s.Mode = CoreMode.Base;
        }
        bool Has() => s.Blocks().Any(b => s.LookOf(b.block) is { Id: "shelf", StyleId: "e" });
        if (!Has())
        {
            BlockType t = s.Catalogue.Type("shelf");
            foreach (Int3 c in GalHack.Structures.Rooms.Detect(new CellMap(s)).Rooms.Where(r => r.Sealed).OrderByDescending(r => r.Cells.Count).SelectMany(r => r.Cells.OrderBy(c => (c.Y, c.Z, c.X)))
                .Concat(s.Cells().Select(c => c.pos + Int3.UnitY).Where(c => !s.Has(c)).OrderBy(c => (c.Y, c.Z, c.X))).ToList()) // (a craft with no such room: in the open, on its deck)
            {
                foreach (Dir front in new[] { Dir.PosZ, Dir.NegZ, Dir.PosX, Dir.NegX })
                {
                    if (Enumerable.Range(1, 2).Any(k => s.Has(c + front.Vec() * k) || s.Has(c + front.Vec() * k + Int3.UnitY))) continue;
                    var (at, b) = LivingTest.At(s, t, c, LivingTest.Facing(front), 4);
                    if (Building.Place(s, at, b, GalHack.Claims.Claim.None) != PlaceError.None) continue;
                    if (!Backs.Of(s).Any(o => o.Type.Id == "shelf")) break;
                    s.Clear(at);
                }
                if (Has()) break;
            }
        }
        if (!Has()) throw new InvalidOperationException("SET-UP MISS: no room of it takes the cupboard");
        Vector3 spot = Play.FlatSpot(_game.Start, 120f, span: 40f);
        Playthrough.Clearing(zone, spot, 70f);
        N.Vector3 stands = (spot + Vector3.Up * (1f - s.Bounds().min.Y * s.Grid.CellSize)).ToNumerics();
        Vessel v = s.Core != null ? Vessel.SpawnBase(zone, s, stands, 0f) : Vessel.SpawnGroundWreck(zone, s, stands, N.Quaternion.Identity);
        if (s.Core == null && v.ClaimWith(roof + new Int3(4, 1, 3)) is { } why) throw new InvalidOperationException($"SET-UP MISS: it won't be claimed: {why}");
        v.Power.ChargeMJ = v.Power.CapacityMJ * 0.74;
        Vector3 At(Vector3 p) => v.ToWorld(p.ToNumerics());
        for (int i = 0; i < 1800 && (v.PendingShapes > 0 || v.View.Waiting > 0); i++) yield return 0;
        Harness.TimeOfDay(zone, HighSun(_game));
        _game.Visor.Visible = false;
        _game.Camera.Fov = _game.Settings.Fov = 75f;
        double bank = 0;
        IEnumerable<int> From(string name, Vector3 eye, Vector3 to)
        {
            _game.FixedCamera = new Transform3D(Basis.LookingAt((At(to) - At(eye)).Normalized(), Vector3.Up), At(eye));
            foreach (int x in _drive.Wait(90)) { if (bank > 0) v.Power.ChargeMJ = v.Power.CapacityMJ * bank; yield return x; }
            foreach (int x in Shot($"{dir}/{name}.png")) yield return x;
        }
        List<DisplayPane> panes = v.View.Displays.Where(d => d.Display.Pane.Shows == Display.Craft).Select(d => d.Display.Pane).ToList();
        _game.FixedCamera = new Transform3D(Basis.Identity, At(panes[0].Middle));
        foreach (int x in _drive.Wait(900)) yield return x; // (its rooms fill with air)
        DisplayPane first = panes.MaxBy(p => (p.Middle.Z, p.Middle.X));
        Vector3 out_ = first.Frame.Basis.Z;
        static Vector3 P(string t) { float[] n = t.Split(',').Select(w => float.Parse(w, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); return new(n[0], n[1], n[2]); }
        var eyes = new List<(string Name, Vector3 Eye, Vector3 To)> { ("3m", first.Middle + out_ * 3f + Vector3.Up * 0.3f, first.Middle), ("near", first.Middle + out_ * 1.1f + Vector3.Up * 0.25f, first.Middle) };
        if (_args.TryGetValue("eyes", out string more)) eyes.AddRange(more.Split('_').Select(e => (e.Split(':')[0], P(e.Split(':')[1].Split('>')[0]), P(e.Split('>')[1]))));
        IEnumerable<int> Look(string state)
        {
            foreach (var (name, eye, to) in eyes) foreach (int x in From($"{name}-{state}", eye, to)) yield return x;
            var d = v.View.Displays.First(d => d.Display.Pane.Shows == Display.Craft).Display;
            GD.Print($"  {state}: {string.Join(", ", d.Pane.Shows.Reads.Select(f => $"{f} {d.Shown[(int)f]:F3}"))}; {panes.Count} cupboards, {v.View.Diagram.Shown.Above.Across} by {v.View.Diagram.Shown.Above.Down} cells, at {v.View.Diagram.Shown.AboveAt} of the picture");
        }
        foreach (int x in Look("whole")) yield return x;
        if (_args.GetValueOrDefault("only") == "whole") { _game.FixedCamera = null; zone.Remove(v); yield break; }
        // Its port edge, two thirds of the way back: hurt over a few metres, its middle gone.
        var hull = s.Blocks().Where(b => s.TypeOf(b.block).IsArmor).Select(b => b.pos).ToList();
        var (min, max) = s.Bounds();
        float reach = MathF.Max(2f, (max.X - min.X) / 9f);
        Int3 hit = hull.MinBy(p => p.X * 2 + Math.Abs(p.Z - (min.Z + (max.Z - min.Z) * 2 / 3)));
        foreach (Int3 p in hull.Where(p => (p - hit).ToVector3().Length() <= reach))
            v.Hits.Shot(p, v.ToWorld(StructureBridge.CellCenter(s, p)).ToNumerics(), N.Vector3.UnitY, s.MaxHp(s.Get(p)) * ((p - hit).ToVector3().Length() < reach / 3 ? 3f : 0.6f), DamageType.Kinetic, wear: true);
        foreach (int x in _drive.Wait(60)) yield return x;
        GD.Print($"  hit at {hit} (port, its x from {min.X} to {max.X}): {v.Hits.Fallen.Count} blocks gone");
        foreach (int x in Look("hit")) yield return x;
        bank = 0.03;
        foreach (int x in Look("low")) yield return x;
        _game.FixedCamera = null;
        zone.Remove(v);
    }
}
