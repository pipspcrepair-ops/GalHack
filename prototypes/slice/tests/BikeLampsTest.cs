using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using PlanetSurface.Terrain;
using Slice.Surface;
using Slice.Vehicles;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The hover bike's lamps (T7.34), at night on open ground, each style beside another bike of its style that nobody rides: out while it stands
/// there, on while it is ridden, each light from its own lens and ahead (a tail lamp's behind), the ground ahead of it lit and none behind;
/// its beams seen as much as there is air to show them; and out again when its rider gets off. Got on and off with F, as a player does.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/BikeLampsTest.tscn
/// </summary>
public partial class BikeLampsTest : FocusScene
{
    protected override double WatchdogMinutes => 8;

    Game.Game _game;
    SurfaceZone Z => _game.Zone;

    /// <summary>A bike's lights that shine now, its lift's glow aside (the omni under it).</summary>
    static List<Light3D> Shining(HoverBike b) => b.Node.FindChildren("*", "Light3D", true, false).Cast<Light3D>().Where(l => l.IsVisibleInTree() && l is SpotLight3D or OmniLight3D { Position.Y: > 0f }).ToList();

    /// <summary>The corners of what is drawn of a bike beside its body: its glass lit, where it is lit now.</summary>
    static List<Vector3> Glass(HoverBike b) => b.Node.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>()
        .Where(m => m.IsVisibleInTree() && m.GetParent().Name == "Lamps" && !m.Name.ToString().StartsWith("Beam"))
        .SelectMany(m => Enumerable.Range(0, m.Mesh.GetSurfaceCount()).SelectMany(i => m.Mesh.SurfaceGetArrays(i)[(int)Mesh.ArrayType.Vertex].AsVector3Array())).ToList();

    static List<MeshInstance3D> Beams(HoverBike b) => b.Node.FindChildren("Beam*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().Where(m => m.IsVisibleInTree()).ToList();

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        Quiet(_game);
        Harness.Spare(_game, "BikeLampsTest's subject is the bike's lamps, never the rider's body");
        _game.ClockScale = 0;
        Vector3 site = Play.FlatSpot(_game.Survivor.WorldFeet, 40f, span: 14f);
        Harness.TimeOfDay(Z, ((0.5 - site.X / Z.Planet.Width) % 1.0 + 1.0) % 1.0);
        List<string> early = new(), dark = new(), astray = new(), unlit = new(), beams = new(), late = new();
        foreach (var style in BikeModel.Styles)
        {
            HoverBike bike = Z.Bikes.Place(Z.Grounds.NaturalAt(site.X, site.Z), 0f, style.Id), other = Z.Bikes.Place(Z.Grounds.NaturalAt(site.X + 5f, site.Z), 0f, style.Id);
            _game.Survivor.PlaceOutside((Z.Grounds.NaturalAt(site.X - 1.4f, site.Z + 0.6f) + Vector3.Up * 0.3f).ToNumerics());
            foreach (int x in Play.Drive.Wait(40)) yield return x;
            Vector3 Ahead(float far) => Z.Grounds.NaturalAt(bike.Position.X + bike.Forward.X * far, bike.Position.Z + bike.Forward.Z * far) + Vector3.Up * 0.6f;
            float before = Z.Light.LightAt(Ahead(12f)), behind = Z.Light.LightAt(Ahead(-12f));
            if (Shining(bike).Count + Glass(bike).Count > 0) early.Add($"{style.Name}: {Shining(bike).Count} lights");

            foreach (int x in Play.Drive.LookAt(bike.Seat, 6)) yield return x;
            foreach (int x in Play.Drive.Tap(Key.F)) yield return x;
            foreach (int x in Play.Drive.Wait(30)) yield return x;
            if (_game.Survivor.OnBike != bike) throw new InvalidOperationException($"SET-UP MISS: F didn't get the sleeper on the {style.Name}");
            List<Light3D> on = Shining(bike);
            List<Vector3> glass = Glass(bike);
            var heads = on.OfType<SpotLight3D>().ToList();
            var tails = on.OfType<OmniLight3D>().ToList();
            GD.Print($"  ({style.Name}: {heads.Count} headlamps, {tails.Count} tail lamps; ground 12 m ahead {before:F2} before, {Z.Light.LightAt(Ahead(12f)):F2} lit; air {Z.AirShareAt(bike.Position):F2}, {Beams(bike).Count} beams)");
            if (heads.Count == 0 || tails.Count == 0 || glass.Count == 0) dark.Add($"{style.Name}: {heads.Count} headlamps, {tails.Count} tail lamps, {glass.Count} corners of lit glass");
            foreach (Light3D l in on)
            {
                bool head = l is SpotLight3D;
                Vector3 at = (l.GetParentNode3D().Transform * l.Transform).Origin;
                float off = glass.Count == 0 ? 99f : glass.Min(p => p.DistanceTo(at)); // (to a corner of its glass: no lens is over 15 cm across from its middle)
                bool ahead = head ? (-l.Transform.Basis.Z).Dot(Vector3.Forward) > 0.98f && at.Z < -0.5f : at.Z > 0.9f;
                if (off > 0.16f || !ahead) astray.Add($"{style.Name}: a {(head ? "headlamp" : "tail lamp")} at {at}, {off:F2} m from its glass");
            }
            float lit = Z.Light.LightAt(Ahead(12f)) - before, back = Z.Light.LightAt(Ahead(-12f)) - behind;
            if (lit < 0.5f || back > 0.05f) unlit.Add($"{style.Name}: {lit:F2} more ahead, {back:F2} more behind");
            if (Shining(other).Count > 0) astray.Add($"{style.Name}: the one beside it, that nobody rides, shines too");

            // Its beams, in this world's air and in none.
            bool air = Z.AirShareAt(bike.Position) > 0f;
            if (Beams(bike).Count != (air ? heads.Count : 0)) beams.Add($"{style.Name}: {Beams(bike).Count} of {heads.Count} seen, air {Z.AirShareAt(bike.Position):F2}");
            Z.SpaceStandIn = _game.Spaceflight.Space;
            foreach (int x in Play.Drive.Wait(30)) yield return x;
            if (Z.AirShareAt(bike.Position) > 0f) throw new InvalidOperationException("SET-UP MISS: there is air in space");
            if (Beams(bike).Count > 0 || Shining(bike).Count != on.Count) beams.Add($"{style.Name}, no air: {Beams(bike).Count} beams seen, {Shining(bike).Count} of {on.Count} lights lit");
            Z.SpaceStandIn = null;

            foreach (int x in Play.Drive.Tap(Key.F)) yield return x;
            foreach (int x in Play.Drive.Wait(10)) yield return x;
            if (_game.Survivor.OnBike != null) throw new InvalidOperationException($"SET-UP MISS: F didn't get the sleeper off the {style.Name}");
            if (Shining(bike).Count + Glass(bike).Count > 0) late.Add($"{style.Name}: {Shining(bike).Count} lights");
            Z.Bikes.Remove(bike);
            Z.Bikes.Remove(other);
            foreach (int x in Play.Drive.Wait(5)) yield return x;
        }
        static string All(List<string> of) => of.Count == 0 ? "" : $"; {of.Count} not: {string.Join("; ", of)}";
        Check(early.Count == 0 && late.Count == 0, $"a hover bike nobody rides has its lamps out, before a ride and after ({BikeModel.Styles.Length} styles{All(early.Concat(late).ToList())})");
        Check(dark.Count == 0, $"ridden, its headlamps and its tail lamp are lit, glass and light ({BikeModel.Styles.Length} styles{All(dark)})");
        Check(astray.Count == 0, $"each light leaves its own lens, the headlamps' ahead and the tail lamp's behind, and no other bike's comes on ({BikeModel.Styles.Length} styles{All(astray)})");
        Check(unlit.Count == 0, $"it lights the ground ahead of it and not behind ({BikeModel.Styles.Length} styles{All(unlit)})");
        Check(beams.Count == 0, $"its beams are seen where there is air, and without any its light stays and they go ({BikeModel.Styles.Length} styles{All(beams)})");
    }
}
