using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Gravity needs power (owner, 12 Dec: "Gravity needs power, definitely"), on a ship in space: a cabin open at its front, its
/// core, generator and container, taken up over the cap into orbit. Unpowered (no fuel, no capacitor, only its core's own charge)
/// a sleeper let go over its floor floats; with a T1 capacitor bank and fuel they come down onto it; the fuel gone and the bank
/// drained, the gravity drops and they float again. (-Extra '--shots=DIR': windowed, a picture of each.)
/// </summary>
public partial class PowerTest
{
    static readonly Int3 GravityChair = new(1, 1, 0), GravityBank = new(-2, 1, -2);

    IEnumerable<int> Gravity(GameData data)
    {
        GD.Print("-- gravity in space needs power --");
        string shots = OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--shots=")).Select(a => a["--shots=".Length..]).FirstOrDefault();
        string text = "schema galhack.blueprint\nversion 1\nname \"Gravity\"\ngrid 1m\nmode flight\n"
            + "block -3..3 0 -3..3 iron-plated\nblock -3..3 5 -3..3 iron-plated\nblock -3 1..4 -3..3 iron-plated\nblock 3 1..4 -3..3 iron-plated\n"
            + "block -2..2 1..4 3 iron-plated\nblock 0 1 -1 core\nblock 2 1 0 generator-t1\nblock -2 1 0 container-t1\n"
            + $"block {GravityChair.X} {GravityChair.Y} {GravityChair.Z} command-chair\n";
        Structure s = Blueprint.Load(text, data.Catalogue, out List<string> errors);
        Check(s != null && errors.Count == 0, $"the cabin's blueprint loads ({string.Join("; ", errors)})");
        if (s == null) yield break;
        s.GravityOn = true;
        Vector3 pad = new Playthrough(_game).FlatSpot(_game.Survivor.WorldFeet, 30f, span: 12f);
        Vessel v = Vessel.Spawn(_game.Zone, TestRows.Ours(s), (pad + Vector3.Up * 3f).ToNumerics(), 0f, landed: true);
        v.Power.ChargeMJ = v.Power.CapacityMJ; // its core's own charge, full
        _game.Survivor.PlaceOutside((v.Body.InParentPosition + N.Vector3.UnitY * 7f).ToGodot().ToNumerics());
        foreach (int x in _drive.Wait(10)) yield return x;
        v.TakeChair(GravityChair);
        Check(_game.Survivor.Sit(v), $"seated in its chair, up over the cap ({_game.Zone.Physics.Zone.Ceiling:F0} m)");

        // Up over the cap with it, seated: it crosses into orbit.
        for (int i = 0; i < 60 * 120 && !_game.Spaceflight.LoadOrbit(); i++) yield return 0;
        var watch = new ClimbStall(_game, v);
        for (int i = 0; i < 60 * 30 && !_game.InOrbit; i++)
        {
            v.Body.InParentPosition = v.Body.InParentPosition with { Y = _game.Zone.Physics.Zone.Ceiling + 1f };
            v.Body.InParentVelocity = N.Vector3.Zero;
            v.Binding.Teleport();
            watch.Tick();
            yield return 0;
        }
        if (!_game.InOrbit) foreach (int x in watch.End()) yield return x;
        Check(_game.InOrbit && v.Zone == _game.Orbit, $"the cabin is in orbit ({_game.Zone.Name}; seated {_game.Survivor.Seated?.Name}, {v.Structure.Mode}, flight {v.Flight != null}, orbit ready {_game.Spaceflight.Orbit?.Ready}, {v.Body.InParentPosition.Y:F0} m)");
        if (!_game.InOrbit) yield break;
        _game.Survivor.StandUp();

        // Let go 2.5 m over its floor: on it 3 s later, or still afloat; a picture from where they are, at its core.
        float overFloor = 0f;
        IEnumerable<int> LetGo(string shot)
        {
            v.Body.InParentVelocity = v.Body.InParentAngularVelocity = N.Vector3.Zero;
            _game.Survivor.PlaceAboard(v, new N.Vector3(0f, 3f, 1.5f));
            foreach (int x in _drive.Wait(180)) yield return x;
            overFloor = v.Body.InParentToLocal(_game.Survivor.WorldFeet.ToNumerics()).Y - 0.5f;
            if (shots == null) yield break;
            foreach (int x in _drive.LookAt(v.ToWorld(new N.Vector3(0f, 1f, -1f)), 20)) yield return x;
            foreach (int x in _drive.Wait(10)) yield return x;
            string file = System.IO.Path.Combine(shots, shot);
            GD.Print(GetViewport().GetTexture().GetImage().SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
        }

        // Unpowered: no fuel and no capacitor, its core's own charge alone.
        foreach (int x in LetGo("gravity-unpowered.png")) yield return x;
        Check(v.Body.Core.On == false && overFloor > 1.5f,
            $"unpowered (no fuel, no capacitor, its core's own {v.Power.ChargeMJ:F2} MJ): no gravity aboard, the sleeper afloat {overFloor:F1} m over its floor (field {v.Body.Core.On})");

        // Powered: a T1 capacitor bank and fuel.
        PlaceError placed = Building.Place(s, GravityBank, Building.Make(s, data.Catalogue.Type("capacitor-t1")), Claim.None);
        v.ApplyEdits();
        v.Storage.Add("biofuel", 40);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in LetGo("gravity-powered.png")) yield return x;
        Check(placed == PlaceError.None && v.Body.Core.On && overFloor < 0.5f,
            $"powered (a T1 capacitor, fuel): gravity aboard, the sleeper on its floor ({overFloor:F1} m over it; placed {placed})");

        // Drained: the fuel gone and the bank run down by its gravity's own draw.
        v.Storage.Remove("biofuel", v.Storage.Count("biofuel"));
        v.Power.BurningUnits = 0;
        v.Power.ChargeMJ = 0.25;
        foreach (int x in _drive.Wait(5)) yield return x;
        bool held = v.Body.Core.On;
        for (int i = 0; i < 60 * 30 && v.Body.Core.On; i++) yield return 0;
        foreach (int x in LetGo("gravity-drained.png")) yield return x;
        Check(held && !v.Body.Core.On && v.Power.ChargeMJ < 1e-6 && overFloor > 1.5f,
            $"drained (no fuel, its bank run down): gravity held while the charge lasted ({held}), then dropped, the sleeper afloat {overFloor:F1} m over its floor");
    }
}
