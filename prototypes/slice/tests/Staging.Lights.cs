using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Ui;
using Slice.Vessels;
using Structure = GalHack.Structures.Structure;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>The CORE tab's light styling panel, on a base with lights: --panel=FILE.png.</summary>
    IEnumerable<int> LightPanelView()
    {
        string file = _args.TryGetValue("panel", out string o) ? o : "user://lightpanel.png";
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        Vector3 site = Play.FlatSpot(_game.Start, 40f, 0.6f, 0.4f, span: 14f);
        _game.Survivor.PlaceOutside((site + new Vector3(0f, 1f, 9f)).ToNumerics());
        foreach (int x in _drive.Wait(60)) yield return x;
        Catalogue cat = _game.Zone.Data.Catalogue;
        var tune = _game.Zone.Data.Handling;
        float g = _game.Zone.Physics.Zone.Strength;
        Structure big = CoreCraft.Ship(cat, true, x => ModeFit.Missing(x, CoreMode.Flight, tune, g).Count == 0);
        BlockType lamp = cat.Types.First(t => t != null && t.IsLight);
        // Three lamps on the hull's top, each on a block of its own (the ship's shape is generated, so no cells are pinned).
        var cells = big.Blocks().Select(x => x.pos + new Int3(0, 1, 0)).Where(c => !big.Has(c)).Distinct()
            .OrderByDescending(c => c.Y).ThenBy(c => Math.Abs(c.X) + Math.Abs(c.Z)).Take(3).ToArray();
        int down = Enumerable.Range(0, Orientations.Count).First(r => Orientations.ToWorld(r, Dir.PosZ) == Dir.NegY); // (a light hangs by its back: on the floor)
        foreach (Int3 c in cells) big.Set(c, Building.Make(big, lamp, rot: down));
        big.SetLight(cells[0], LightSettings.Make(0xff3322, LightAnim.Pulse, 0.5f));
        big.DirtyChunks.Clear();
        Vessel b = Vessel.SpawnBase(_game.Zone, big, (_game.Zone.Grounds.NaturalAt(site.X, site.Z) + Vector3.Up * 1.4f).ToNumerics(), 0f);
        foreach (var (p, _) in big.Blocks().ToList()) b.ClearGround(p);
        foreach (int x in _drive.Wait(20)) yield return x;
        foreach (int x in _drive.Board(b)) yield return x;
        foreach (int x in _drive.Wait(20)) yield return x;
        _game.LightEdit = cells[0];
        foreach (int x in Play.OpenMenu(MenuTab.Core)) yield return x;
        foreach (int x in _drive.Wait(6)) yield return x;
        foreach (int x in Shot(file)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
    }

    /// <summary>
    /// The lamps at night, on a base of two rooms, one lit by each light, with a spotlight outside on a wall ten metres off: --out=DIR,
    /// a picture of each room, each lamp close by, the spotlight, its beam from the side and what it lights. --step=N sets every lamp's
    /// brightness that many steps from today's (-2 the dimmest, 3 the brightest).
    /// </summary>
    IEnumerable<int> LampsView()
    {
        string dir = _args.GetValueOrDefault("out", "lamps");
        System.IO.Directory.CreateDirectory(dir);
        Harness.TimeOfDay(_game.Zone, Num("time", 0f));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        foreach (int x in _drive.Wait(2)) yield return x;
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Lamps", Mode = CoreMode.Base };
        Block wall = Building.Make(s, cat.Type("iron-plated"));
        BlockType lamp = cat.Type("light");
        static int Rot(Dir up, Dir back) => Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == back && Orientations.ToWorld(o, Dir.PosY) == up);
        // Two rooms side by side, seven metres square and four high inside, a wall between them.
        for (int x = -8; x <= 8; x++) for (int y = 0; y <= 5; y++) for (int z = -4; z <= 4; z++)
            if (Math.Abs(x) == 8 || x == 0 || Math.Abs(z) == 4 || y is 0 or 5) s.Set(new Int3(x, y, z), wall);
        var hung = new[] { new Int3(-4, 4, 0), new Int3(4, 4, 0) };
        for (int k = 0; k < 2; k++) s.Set(hung[k], Building.Make(s, lamp, rot: Rot(Dir.PosZ, Dir.PosY), style: k));
        for (int k = 0; k < 2; k++) s.Set(new Int3(-4 + k * 8, 3, 3), Building.Make(s, lamp, rot: Rot(Dir.PosY, Dir.PosZ), style: k));
        // Outside: a spotlight on the end wall, and a wall ten metres from it.
        var spot = new Int3(9, 3, 0);
        s.Set(spot, Building.Make(s, cat.Type("spotlight"), rot: Rot(Dir.PosY, Dir.NegX)));
        for (int x = 9; x <= 19; x++) for (int z = -4; z <= 4; z++) s.Set(new Int3(x, 0, z), wall);
        for (int y = 1; y <= 6; y++) for (int z = -4; z <= 4; z++) s.Set(new Int3(19, y, z), wall);
        s.SetCore(new Int3(-7, 1, -3), Building.Make(s, cat.CoreType), Claim.Sleepers);
        int step = (int)Num("step", 0f);
        foreach (var (p, b) in s.Blocks().ToList())
            if (s.TypeOf(b).IsLight) s.SetLight(p, s.LightAt(p).WithStep(step));
        s.DirtyChunks.Clear();
        Vector3 ground = Play.FlatSpot(_game.Start, 70f, span: 24f);
        Vessel v = Vessel.SpawnBase(_game.Zone, s, (ground + Vector3.Up * 0.5f).ToNumerics(), 0f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(ground.X, ground.Z + 16f) + Vector3.Up * 0.2f).ToNumerics());
        v.Power.ChargeMJ = v.Power.CapacityMJ; // (its core's bank: a base starts with none)
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        _game.Visor.Visible = false;
        GD.Print($"LAMPS powered {v.Powered}, {v.Power.ChargeMJ:F2} of {v.Power.CapacityMJ:F2} MJ, every lamp {LightSettings.LevelNames[Math.Clamp(step + LightSettings.Middle, 0, LightSettings.Levels.Length - 1)]}");
        foreach (var (name, eye, to) in new[]
        {
            ("room-a", new Vector3(-7.2f, 2.2f, -3.2f), new Vector3(-2.5f, 2.6f, 2.5f)), ("room-b", new Vector3(0.8f, 2.2f, -3.2f), new Vector3(5.5f, 2.6f, 2.5f)),
            ("near-a", new Vector3(-4.7f, 2.9f, -1.1f), new Vector3(-4f, 4.2f, 0f)), ("near-b", new Vector3(3.3f, 2.9f, -1.1f), new Vector3(4f, 4.2f, 0f)),
            ("wall-a", new Vector3(-4.9f, 2.6f, 1.6f), new Vector3(-4f, 3f, 3.5f)), ("wall-b", new Vector3(3.1f, 2.6f, 1.6f), new Vector3(4f, 3f, 3.5f)),
            ("spot-near", new Vector3(10.2f, 2.6f, -1.4f), new Vector3(9f, 3f, 0f)), ("spot-side", new Vector3(13f, 3.4f, -13f), new Vector3(14f, 3f, 0f)),
            ("spot-wall", new Vector3(10.5f, 2.2f, -3.4f), new Vector3(19f, 3f, 0.5f)),
        })
        {
            Vector3 at = v.ToWorld(eye.ToNumerics()), look = v.ToWorld(to.ToNumerics());
            _game.FixedCamera = new Transform3D(Basis.LookingAt((look - at).Normalized(), Vector3.Up), at);
            foreach (int x in _drive.Wait(40)) yield return x;
            foreach (int x in Shot($"{dir}/{name}.png")) yield return x;
        }
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }

    /// <summary>
    /// Every spotlight style at night on a wall, a floor and a ceiling, lit one at a time: --view=spots --out=DIR, STYLE-MOUNT.png.
    /// </summary>
    IEnumerable<int> SpotsView()
    {
        string dir = _args.GetValueOrDefault("out", "spots");
        System.IO.Directory.CreateDirectory(dir);
        Harness.TimeOfDay(_game.Zone, Num("time", 0f));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        foreach (int x in _drive.Wait(2)) yield return x;
        Catalogue cat = _game.Zone.Data.Catalogue;
        BlockType spot = cat.Type("spotlight");
        var s = new Structure(cat) { Name = "Spots", Mode = CoreMode.Base };
        Block plate = Building.Make(s, cat.Type("iron-plated"));
        static int Rot(Dir back, Dir tilt) => Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == back && Orientations.ToWorld(o, Dir.NegY) == tilt);
        // A floor and a roof, a wall between them at their back, open at the front and the ends.
        for (int x = -12; x <= 12; x++)
        {
            for (int z = -9; z <= 0; z++) { s.Set(new Int3(x, 0, z), plate); s.Set(new Int3(x, 8, z), plate); }
            for (int y = 0; y <= 8; y++) s.Set(new Int3(x, y, 1), plate);
        }
        var mounts = new[]
        {
            (Name: "wall", At: new Int3(0, 5, 0), Rot: Rot(Dir.PosZ, Dir.NegY), Eye: new Vector3(-4.5f, 4.5f, -6.5f), To: new Vector3(0.6f, 3.6f, -1f)),
            (Name: "floor", At: new Int3(0, 1, -3), Rot: Rot(Dir.NegY, Dir.PosZ), Eye: new Vector3(-4.5f, 3.2f, -8.5f), To: new Vector3(0.6f, 3f, -1.5f)),
            (Name: "ceiling", At: new Int3(0, 7, -3), Rot: Rot(Dir.PosY, Dir.PosZ), Eye: new Vector3(-4.5f, 4.4f, -8.5f), To: new Vector3(0.6f, 4.4f, -1.5f)),
        };
        Int3 Cell(int style, int mount) => mounts[mount].At + new Int3(-9 + style * 6, 0, 0);
        for (int k = 0; k < spot.StyleCount; k++) for (int m = 0; m < mounts.Length; m++)
        {
            Block b = Building.Make(s, spot, rot: mounts[m].Rot, style: k);
            b.Flags |= BlockFlags.Off;
            s.Set(Cell(k, m), b);
        }
        s.SetCore(new Int3(12, 1, 0), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vector3 ground = Play.FlatSpot(_game.Start, 70f, span: 28f);
        Vessel v = Vessel.SpawnBase(_game.Zone, s, (ground + Vector3.Up * 0.5f).ToNumerics(), 0f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(ground.X, ground.Z + 16f) + Vector3.Up * 0.2f).ToNumerics());
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        _game.Visor.Visible = false;
        GD.Print($"LAMPS powered {v.Powered}");
        for (int k = 0; k < spot.StyleCount; k++) for (int m = 0; m < mounts.Length; m++)
        {
            v.FlagBlock(Cell(k, m), BlockFlags.Off, false, t => t.IsSpotlight);
            var by = new Vector3(-9 + k * 6, 0f, 0f);
            Vector3 at = v.ToWorld((mounts[m].Eye + by).ToNumerics()), look = v.ToWorld((mounts[m].To + by).ToNumerics());
            _game.FixedCamera = new Transform3D(Basis.LookingAt((look - at).Normalized(), Vector3.Up), at);
            foreach (int x in _drive.Wait(30)) yield return x;
            foreach (int x in Shot($"{dir}/{(char)('a' + k)}-{mounts[m].Name}.png")) yield return x;
            v.FlagBlock(Cell(k, m), BlockFlags.Off, true, t => t.IsSpotlight);
        }
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }

    /// <summary>
    /// A big ship's lights at night: --view=hall --out=DIR, the hall under its 12 lamps (--step=N, the brightest unless named) from each
    /// end and its middle with someone standing in it, the floor's brightness printed along it, then its 20 spotlights from the pilot's
    /// chair, from outside ahead and from the stern. --file=PATH: a blueprint's own ship instead, looked at from --eyes=x,y,z>x,y,z;...
    /// </summary>
    IEnumerable<int> HallView()
    {
        string dir = _args.GetValueOrDefault("out", "hall");
        System.IO.Directory.CreateDirectory(dir);
        Harness.TimeOfDay(_game.Zone, Num("time", 0f));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        foreach (int x in _drive.Wait(2)) yield return x;
        Catalogue cat = _game.Zone.Data.Catalogue;
        var looks = new List<(string Name, Vector3 Eye, Vector3 To)>
        {
            ("end-a", new(-19.6f, 2.2f, -0.5f), new(19f, 3.5f, -0.5f)), ("middle", new(-0.5f, 2.2f, -8.6f), new(6f, 2.5f, 8f)), ("end-b", new(18.6f, 2.2f, -0.5f), new(-20f, 3.5f, -0.5f)),
            ("chair", LampCraft.Chair + new Vector3(0f, 6f, 0f), LampCraft.Chair + new Vector3(0f, 0f, -22f)), ("ahead", new(16f, 9f, -46f), new(-1f, 5f, -8f)), ("stern", new(24f, 9f, 34f), new(0f, 5f, 8f)),
        };
        Structure s;
        if (_args.TryGetValue("file", out string file))
        {
            s = Blueprint.Load(System.IO.File.ReadAllText(file), cat, out var errors);
            GD.Print($"HALL {file}: {errors.Count} errors {string.Join("; ", errors.Take(3))}");
            static Vector3 At(string t) { float[] v = t.Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); return new(v[0], v[1], v[2]); }
            looks = _args["eyes"].Split(';').Select((t, i) => ($"file-{i}", At(t.Split('>')[0]), At(t.Split('>')[1]))).ToList();
        }
        else s = LampCraft.Make(cat, new Random(1), step: (int)Num("step", 3f)).S;
        Vector3 ground = Play.FlatSpot(_game.Start, 90f, span: 50f);
        float low = s.Blocks().Min(b => b.pos.Y);
        Vessel v = Vessel.SpawnBase(_game.Zone, s, (ground + Vector3.Up * (0.6f - low)).ToNumerics(), 0f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(ground.X, ground.Z + 45f) + Vector3.Up * 0.2f).ToNumerics());
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        _game.Visor.Visible = false;
        foreach (var (name, eye, to) in looks)
        {
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            Vector3 at = v.ToWorld(eye.ToNumerics()), look = v.ToWorld(to.ToNumerics());
            _game.FixedCamera = new Transform3D(Basis.LookingAt((look - at).Normalized(), Vector3.Up), at);
            foreach (int x in _drive.Wait(90)) yield return x;
            Image image = _game.GetViewport().GetTexture().GetImage();
            image.SavePng($"{dir}/{name}.png");
            var floor = Enumerable.Range(0, 8).Select(i => -17.5f + i * 5f).Select(x => (X: x, Lum: Bright(image, v.ToWorld(new System.Numerics.Vector3(x, 0.5f, -0.5f))))).Where(q => q.Lum != null);
            var lit = v.View.FindChildren("*", "Light3D", true, false).Cast<Light3D>().Where(l => l.IsVisibleInTree()).ToList();
            GD.Print($"HALL {name}: powered {v.Powered}, {lit.OfType<OmniLight3D>().Count()} lamps and {lit.OfType<SpotLight3D>().Count()} spotlights lit; floor {string.Join(", ", floor.Select(q => $"x {q.X:F0}: {q.Lum:F3}"))}");
        }
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
