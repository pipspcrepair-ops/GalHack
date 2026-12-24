using System;
using System.Collections.Generic;
using System.IO;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Planets.Gen;
using Slice.Vehicles;
using Slice.Vessels;
using Weather.Model;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>Puts a hover bike on toolbar slot 2.</summary>
    void GiveBike()
    {
        _game.Pack.Storage.Add("hover-bike", 1);
        _game.Pack.Grid[1].Item = "hover-bike";
        _game.Pack.Grid[1].Count = 1;
        _game.Pack.Grid.Reconcile();
    }

    /// <summary>The hover bike set down from the toolbar, mounted with F, and ridden at speed, seen from behind.</summary>
    IEnumerable<int> HoverBikeView()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.36));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        GiveBike();
        foreach (int x in Play.Select(1)) yield return x;
        foreach (int x in _drive.LookAt(_game.Survivor.WorldFeet + new Vector3(0f, -1f, 0f) + Flat(_game.Survivor.WorldLook()) * 2.5f, 6)) yield return x;
        foreach (int x in _drive.Click()) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;
        foreach (int x in _drive.Tap(Key.F)) yield return x;
        foreach (int x in _drive.Wait(5)) yield return x;
        _game.ThirdPerson = true;
        _game.Controls.Hold(Key.W);
        _game.Controls.Hold(Key.Shift);
        foreach (int x in _drive.Wait(150)) yield return x;
    }

    /// <summary>
    /// The bikes' lamps at midnight, each style in turn (--dir=): standing with nobody on it, out; and ridden, lit, from ahead, from behind, from
    /// off to one side (its light on the open ground, and on and past a wall ahead of it), and as its rider sees it.
    /// </summary>
    IEnumerable<int> BikeLampsView()
    {
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.ClockScale = 0;
        _game.Visor.Visible = false;
        string dir = _args.GetValueOrDefault("dir", "bike-lamps");
        Directory.CreateDirectory(dir);
        Vector3 site = Play.FlatSpot(_game.Survivor.WorldFeet, 40f, span: 40f);
        Fell(site, 40f);
        Harness.TimeOfDay(_game.Zone, ((0.5 - site.X / _game.Zone.Planet.Width) % 1.0 + 1.0) % 1.0);
        var s = new Structure(_game.Zone.Data.Catalogue) { Name = "Wall" };
        for (int x = 0; x < 6; x++) for (int y = 0; y < 4; y++) s.Set(new Int3(x, y, 0), Building.Make(s, s.Catalogue.Type("iron-plated")));
        s.SetCore(new Int3(0, 0, 1), Building.Make(s, s.Catalogue.CoreType), GalHack.Claims.Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vector3 foot = Ground(site + new Vector3(1f, 0f, -12f)); // (its left end before the bike, so half the light goes by it)
        Vessel.SpawnBase(_game.Zone, s, new N.Vector3(foot.X, foot.Y + 0.3f, foot.Z), 0f);
        IEnumerable<int> From(string tag, Vector3 eye, Vector3 at)
        {
            _game.FixedCamera = new Transform3D(Basis.LookingAt(at - eye, Vector3.Up), eye);
            foreach (int x in _drive.Wait(12)) yield return x;
            foreach (int x in Shot(Path.Combine(dir, $"{tag}.png"))) yield return x;
        }
        foreach (var style in BikeModel.Styles)
        {
            HoverBike bike = _game.Bikes.Place(Ground(site), 0f, style.Id);
            _game.Survivor.PlaceOutside((site + new Vector3(0f, 1f, 9f)).ToNumerics());
            foreach (int x in _drive.Wait(60)) yield return x;
            Vector3 mid = bike.Position + Vector3.Up * 0.3f;
            foreach (int x in From($"{style.Id}-1-out", mid + new Vector3(3.2f, 0.9f, -4.4f), mid)) yield return x;
            _game.FixedCamera = null;
            if (!_game.Survivor.Mount(bike)) throw new InvalidOperationException("SET-UP MISS: the sleeper can't mount the bike");
            _game.ThirdPerson = true;
            foreach (int x in _drive.Wait(40)) yield return x;
            GD.Print($"BIKE LAMPS {style.Name}: lit {bike.Lit}, air {_game.Zone.AirShareAt(mid):F2}");
            foreach (int x in From($"{style.Id}-2-front", mid + new Vector3(3.2f, 0.9f, -4.4f), mid)) yield return x;
            foreach (int x in From($"{style.Id}-3-behind", mid + new Vector3(-2.2f, 1.2f, 4.2f), mid)) yield return x;
            foreach (int x in From($"{style.Id}-4-aside", mid + new Vector3(-13f, 6f, 1f), mid + new Vector3(1f, -0.5f, -9f))) yield return x;
            _game.FixedCamera = null;
            _game.ThirdPerson = false;
            foreach (int x in _drive.Wait(20)) yield return x;
            foreach (int x in Shot(Path.Combine(dir, $"{style.Id}-5-seat.png"))) yield return x;
            // What its lamps cost the graphics card from the seat, its beams across the view: with them and without, turn about.
            Rid view = _game.GetViewport().GetViewportRid();
            RenderingServer.ViewportSetMeasureRenderTime(view, true);
            var lamps = bike.Node.GetNode<Node3D>("Lamps");
            var spent = new (double Ms, int Frames)[2];
            for (int turn = 0; turn < 8; turn++)
            {
                foreach (Node n in lamps.GetChildren()) ((Node3D)n).Visible = turn % 2 == 0;
                foreach (int x in _drive.Wait(10)) yield return x;
                for (int n = 0; n < 60; n++)
                {
                    yield return 0;
                    ref var side = ref spent[turn % 2];
                    side = (side.Ms + RenderingServer.ViewportGetMeasuredRenderTimeGpu(view), side.Frames + 1);
                }
            }
            GD.Print($"BIKE LAMPS {style.Name}: the graphics card {spent[0].Ms / spent[0].Frames:F2} ms a frame with its lamps, {spent[1].Ms / spent[1].Frames:F2} without");
            _game.Survivor.Dismount();
            foreach (int x in _drive.Wait(5)) yield return x;
            _game.Bikes.Remove(bike);
        }
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.X, 0f, v.Z).Normalized();
}
