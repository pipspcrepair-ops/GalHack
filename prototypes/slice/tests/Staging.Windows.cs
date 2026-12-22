using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Vessels;
using Block = GalHack.Structures.Block;
using Structure = GalHack.Structures.Structure;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>
    /// Window blocks in each frame style (T7.34's windows row): a hall whose front holds a pane of window-block, one of glass-plated and a
    /// raked row of glass-plated wedges over flat glass, and beside it a glass box with a corner, a free edge and thin panes; filmed in each
    /// style from outside and in, by day and by night, as a base or (--ship=1) a landed ship; or (--space=1) beside the Skiff once it has
    /// climbed into orbit. --dir=DIR, WHERE-VIEW-STYLE-TIME.png. The ground run prints each stock craft's triangles in each style.
    /// </summary>
    IEnumerable<int> WindowsView()
    {
        string dir = _args.GetValueOrDefault("dir", "windows");
        System.IO.Directory.CreateDirectory(dir);
        bool space = Num("space", 0f) > 0.5f, ship = Num("ship", 0f) > 0.5f;
        if (space)
        {
            foreach (int x in ToOrbit()) yield return x;
            if (!_game.InOrbit) { GD.Print("WINDOWS never reached orbit"); yield break; }
        }
        var zone = _game.Zone;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Weather.Bridge.Calm = true;
        zone.Wildlife.Frozen = true;
        _game.Visor.Visible = false;
        Catalogue cat = zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Windows", Mode = ship ? CoreMode.Flight : CoreMode.Base };
        Block plate = Building.Make(s, cat.Type("iron-plated"));
        // A hall twelve wide, four high and seven deep inside; its front (z = 0, facing -z) holds the panes.
        for (int x = -7; x <= 7; x++) for (int y = 0; y <= 5; y++) for (int z = 0; z <= 8; z++)
            if (Math.Abs(x) == 7 || y is 0 or 5 || z is 0 or 8) s.Set(new Int3(x, y, z), plate);
        for (int x = -6; x <= -3; x++) for (int y = 1; y <= 3; y++) s.Set(new Int3(x, y, 0), Building.Make(s, cat.Type("window-block")));
        for (int x = -1; x <= 2; x++) for (int y = 1; y <= 3; y++) s.Set(new Int3(x, y, 0), Building.Make(s, cat.Type("glass-plated")));
        // The raked row: wedges along the roof's front edge, over flat glass, as a canopy is built (the rover's windscreen's way round).
        for (int x = 4; x <= 6; x++)
        {
            s.Set(new Int3(x, 5, 0), Building.Make(s, cat.Type("glass-plated"), cat.Shape("slope")));
            for (int y = 1; y <= 4; y++) s.Set(new Int3(x, y, 0), Building.Make(s, cat.Type("glass-plated")));
        }
        // The box: glass on two sides and on top round a corner, a wall of it standing free, a thin pane in a post's side.
        for (int x = 8; x <= 12; x++) for (int z = 0; z <= 3; z++) s.Set(new Int3(x, 0, z), plate);
        for (int y = 1; y <= 2; y++)
        {
            for (int x = 8; x <= 10; x++) s.Set(new Int3(x, y, 0), Building.Make(s, cat.Type("glass-plated")));
            for (int z = 1; z <= 3; z++) s.Set(new Int3(10, y, z), Building.Make(s, cat.Type("glass-plated")));
        }
        for (int x = 8; x <= 10; x++) for (int z = 0; z <= 3; z++) s.Set(new Int3(x, 3, z), Building.Make(s, cat.Type("glass-plated")));
        s.Set(new Int3(12, 1, 0), Building.Make(s, cat.Type("glass-plated"), cat.Shape("half")));
        s.Set(new Int3(12, 1, 1), Building.Make(s, cat.Type("glass-plated"), cat.Shape("half")));
        BlockType lamp = cat.Types.Skip(1).First(t => t.Function == "light" && t.Group == null);
        foreach (var (lx, lz) in new[] { (-4, 7), (3, 7) }) s.Set(new Int3(lx, 4, lz), Building.Make(s, lamp));
        s.SetCore(new Int3(6, 1, 7), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vector3 at;
        if (space) at = _game.Camera.GlobalPosition + new Vector3(0f, -4f, -40f); // (ahead of the Skiff where it hangs in orbit)
        else
        {
            Vector3 ground = Play.FlatSpot(_game.Start, 70f, span: 20f);
            at = ground + Vector3.Up * 0.5f;
            _game.Survivor.PlaceOutside((zone.Grounds.NaturalAt(ground.X, ground.Z + 14f) + Vector3.Up * 0.2f).ToNumerics());
        }
        Vessel v = ship && !space ? Vessel.Spawn(zone, s, (at + Vector3.Up * 0.6f).ToNumerics(), 0f, landed: true) : Vessel.SpawnBase(zone, s, at.ToNumerics(), 0f);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in space ? _drive.Wait(90) : _drive.UntilSettled(60)) yield return x; // (orbit streams no ground)
        string where = space ? "space" : ship ? "ship" : "base";
        if (!space && !ship) Counted(cat);
        foreach (WindowFrame frame in Enum.GetValues<WindowFrame>())
        {
            foreach (var (p, b) in s.Blocks().ToList())
                if (s.TypeOf(b).IsArmor && s.TypeOf(b).Transparent) { Block framed = b; framed.Frame = p.X is -4 or -3 && p.Z == 0 ? (WindowFrame)(((int)frame + 1) % 3) : frame; s.Set(p, framed); } // (that pane's right half in the next style: two side by side)
            v.ApplyEdits();
            foreach (int x in _drive.Wait(20)) yield return x;
        foreach (var (time, when) in space ? new[] { (-1.0, "as-is") } : new[] { (HighSun(_game), "day"), (0.0, "night") })
        {
            if (time >= 0) Harness.TimeOfDay(zone, time);
            foreach (var (view, eye, to) in new[]
            {
                ("outside", new Vector3(-1f, 2.6f, -7f), new Vector3(0f, 2.6f, 0f)), ("outside-corner", new Vector3(-1.2f, 1.9f, -1.9f), new Vector3(-2.65f, 0.75f, -0.45f)),
                ("outside-fold", new Vector3(5.1f, 5.2f, -1.7f), new Vector3(3.9f, 4.5f, -0.4f)), ("box", new Vector3(13.2f, 3.6f, -3.2f), new Vector3(10f, 1.8f, 0.6f)),
                ("styles", new Vector3(-4.6f, 2.3f, -3.2f), new Vector3(-4.5f, 2f, 0f)), ("inside", new Vector3(0f, 2.2f, 7.2f), new Vector3(0f, 2.4f, 0f)), ("inside-wedge", new Vector3(3.5f, 2.4f, 3f), new Vector3(5f, 4.6f, 0f)),
                ("hole", new Vector3(-1.4f, 2.8f, -3.4f), new Vector3(0.6f, 2f, 0f)),
            })
            {
                Vector3 e = v.ToWorld(eye.ToNumerics()), l = v.ToWorld(to.ToNumerics());
                _game.FixedCamera = new Transform3D(Basis.LookingAt((l - e).Normalized(), Vector3.Up), e);
                if (view == "hole")
                {
                    // Shot out of the glass-plated pane: one from its middle, one from its edge, and the wall over another.
                    foreach (Int3 p in new[] { new Int3(0, 2, 0), new Int3(2, 1, 0), new Int3(-1, 4, 0) }) Damage.Hit(s, p, DamageType.Kinetic, 1e6f, new DamageReport());
                    v.ApplyEdits();
                }
                foreach (int x in _drive.Wait(40)) yield return x;
                _game.GetViewport().GetTexture().GetImage().SavePng($"{dir}/{where}-{view}-{frame}-{when}.png");
                if (view == "hole")
                {
                    foreach (Int3 p in new[] { new Int3(0, 2, 0), new Int3(2, 1, 0) }) { Block back = Building.Make(s, cat.Type("glass-plated")); back.Frame = frame; s.Set(p, back); }
                    s.Set(new Int3(-1, 4, 0), plate);
                    v.ApplyEdits();
                }
            }
        }
        }
        GD.Print($"WINDOWS {where}: shots in {dir}");
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }

    /// <summary>What each stock craft with windows draws, in triangles, in each frame style.</summary>
    static void Counted(Catalogue cat)
    {
        foreach (BlueprintSet.Design d in BlueprintSet.All)
        {
            if (d.Fixture) continue;
            Structure c = null;
            try { c = Blueprint.Load(d.Make(cat), cat, out _); } catch (InvalidOperationException) { }
            if (c == null || !c.Blocks().Any(b => c.TypeOf(b.block).IsArmor && c.TypeOf(b.block).Transparent)) continue;
            var each = new List<string>();
            foreach (WindowFrame frame in Enum.GetValues<WindowFrame>())
            {
                foreach (var (p, b) in c.Blocks().ToList())
                    if (c.TypeOf(b).IsArmor && c.TypeOf(b).Transparent) { Block framed = b; framed.Frame = frame; c.Set(p, framed); }
                int all = 0;
                foreach (Int3 k in c.Chunks.Keys.ToList())
                {
                    var m = GalHack.Structures.Presentation.ChunkMesher.Build(c, k, colliders: false);
                    all += (m.Opaque.Indices.Count + m.Glass.Indices.Count) / 3;
                }
                each.Add($"{frame} {all}");
            }
            GD.Print($"  TRIS {d.File}: {string.Join(", ", each)}");
        }
    }
}
