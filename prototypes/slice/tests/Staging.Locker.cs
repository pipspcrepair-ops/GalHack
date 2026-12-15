using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using WeatherKind = Weather.Model.WeatherKind;
using S = GalHack.Structures;

namespace Slice.Tests;

public partial class Staging
{
    /// <summary>
    /// F8's built locker: two lockers built side by side against a wall on a base of ours through the build tool's own path, framed
    /// from a person's eye two metres in front of them (--time).
    /// </summary>
    IEnumerable<int> LockerView()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.36));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        S.Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new S.Structure(cat) { Name = "Locker base", Mode = S.CoreMode.Base };
        for (int x = -3; x <= 3; x++)
            for (int z = -2; z <= 2; z++) s.Set(new S.Int3(x, 0, z), S.Building.Make(s, cat.Type("iron-plated")));
        for (int x = -3; x <= 3; x++)
            for (int y = 1; y <= 3; y++) s.Set(new S.Int3(x, y, -2), S.Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new S.Int3(3, 1, 2), S.Building.Make(s, cat.CoreType), GalHack.Claims.Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vector3 site = Play.FlatSpot(_game.Start, 24f, 1.0f, 0.6f);
        Vessels.Vessel v = Vessels.Vessel.SpawnBase(_game.Zone, TestRows.Ours(s), (site with { Y = _game.Zone.Grounds.Natural(site.X, site.Z) - 0.2f }).ToNumerics(), 0f);
        S.Orientations.TryParse("+y+z", out int facing); // used from the room, its back to the wall
        foreach (int x in new[] { -1, 0 })
        {
            S.Block locker = S.Building.Make(s, cat.Type("locker"), rot: facing);
            string why = _game.Builder.Restore(v, new S.Int3(x, 1, -1), locker, locker.Hp);
            GD.Print($"LOCKER at {x}: {why ?? "built"}");
        }
        foreach (int x in _drive.Wait(10)) yield return x;
        Vector3 eye = v.ToWorld(new System.Numerics.Vector3(-0.5f, 0.5f + 1.6f, 1.6f)), at = v.ToWorld(new System.Numerics.Vector3(-0.5f, 0.5f + 1.0f, -1f));
        _game.FixedCamera = new Transform3D(Basis.LookingAt(at - eye, Vector3.Up), eye);
        foreach (int x in _drive.Wait(30)) yield return x;
    }
}
