using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>--view=brokenfab: the first fabricator working, idle, without power and broken, side by side, the other three working behind them, two PNGs a second apart in --dir, with how fast each one's parts go.</summary>
public sealed partial class Staging
{
    IEnumerable<int> BrokenFabs()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.4));
        _game.Zone.Weather.Sim.Snap(Weather.Model.WeatherKind.Clear);
        _game.Visor.Visible = false;
        string dir = _args.GetValueOrDefault("dir", ".");
        Catalogue cat = _game.Zone.Data.Catalogue;
        string[] states = { "working", "idle", "no power", "broken", "working", "working", "working" };
        string[] kinds = { "fabricator-t1", "fabricator-t1", "fabricator-t1", "fabricator-t1", "portable-fabricator", "fabricator-t2", "fabricator-t3" };
        Vector3 site = Play.FlatSpot(_game.Start, 60f, 0.4f, 0.5f, span: 18f);
        _game.Survivor.PlaceOutside((site + new Vector3(-16f, 1f, -10f)).ToNumerics());
        foreach (int f in _drive.Wait(30)) yield return f;
        Fell(site, 26f);
        var fab = new Int3(1, 1, 1);
        var bases = new List<Vessel>();
        for (int i = 0; i < states.Length; i++)
        {
            var s = new Structure(cat) { Name = states[i], Mode = CoreMode.Base };
            for (int x = -1; x <= (i < 4 ? 2 : 4); x++)
                for (int z = -1; z <= 7; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
            BlockType t = cat.Type(kinds[i]);
            Int3 at = fab - Footprint.Box(t, Orientations.Identity).min - new Int3(1, 0, 1);
            s.Set(at, Building.Make(s, t));
            s.Set(new Int3(0, 1, 5) - Footprint.Box(cat.Type("capacitor-t1"), Orientations.Identity).min, Building.Make(s, cat.Type("capacitor-t1")));
            s.SetCore(new Int3(i < 4 ? 2 : 4, 1, 5), Building.Make(s, cat.CoreType), Claim.Sleepers);
            s.Set(new Int3(-1, 1, 6), Building.Make(s, cat.Type("container-t1")));
            s.DirtyChunks.Clear();
            Vessel v = Vessel.SpawnBase(_game.Zone, s, (site + (i < 4 ? new Vector3((i - 1.5f) * 4.2f, 0.55f, -4f) : new Vector3((i - 5f) * 6.5f, 0.55f, 5f))).ToNumerics(), 0f);
            foreach (var (c, _) in s.Blocks().ToList()) v.ClearGround(c);
            v.Storage.Add("iron-bar", 250);
            v.Storage.Add("graphite", 250);
            bases.Add(v);
            if (states[i] != "no power") v.Power.ChargeMJ = v.Power.CapacityMJ; // STAGING: charged
            if (states[i] != "idle") GD.Print($"  {kinds[i]} {states[i]}: {v.Machines.Values.First().Order("iron-plate", 400).Status}");
        }
        foreach (int f in _drive.Wait(90)) yield return f;
        Vessel hit = bases[3];
        Int3 cell = hit.Machines.Keys.First();
        double was = hit.Structure.SpoolAt(cell)?.Speed ?? -1;
        hit.Hits.Shot(cell, hit.ToWorld(N.Vector3.One).ToNumerics(), N.Vector3.UnitY, hit.Structure.MaxHp(hit.Structure.Get(cell)) * 0.8f, DamageType.Kinetic, wear: true);
        foreach (int f in _drive.Wait(150)) yield return f;
        Vector3 eye = site + new Vector3(2f, 5f, (float)Num("ez", -15)), look = site + new Vector3(0f, 1.8f, 0f);
        _game.FixedCamera = new Transform3D(Basis.LookingAt((look - eye).Normalized(), Vector3.Up), eye);
        foreach (int f in _drive.Wait(20)) yield return f;
        double Clock(Vessel v) => v.Structure.SpoolAt(v.Machines.Keys.First())?.Clock ?? -1;
        var clocks = bases.Select(Clock).ToList();
        foreach (int f in Shot($"{dir}/fabs-a.png")) yield return f;
        foreach (int f in _drive.Wait(60)) yield return f;
        foreach (int f in Shot($"{dir}/fabs-b.png")) yield return f;
        for (int i = 0; i < states.Length; i++)
            GD.Print($"  {kinds[i]} {states[i]}: its parts went {Clock(bases[i]) - clocks[i]:F2} s on between the two, powered {bases[i].Powered}, broken {bases[i].Structure.Get(bases[i].Machines.Keys.First()).Broken}, making {bases[i].Machines.Values.First().Current != null}{(i == 3 ? $" (at {was:F1} of full speed before it was shot)" : "")}");
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
