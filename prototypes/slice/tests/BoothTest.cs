using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Game;
using Slice.Items;
using Slice.Player;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The healing booth (F8; owner, 14 and 15 Dec), through the real game on a fresh world every run. It is not on the tech tree and its
/// recipe is locked; one in the bag opens it for the sleeper who holds it, and it is still not on the tree. On a base with a capacitor,
/// E at each of its looks gives a hurt sleeper all their health back at once, off the bank; switched off or short of charge, or with
/// nothing to heal, it does nothing and takes nothing. With a window, a picture of each look at its user's eye, and of an open doorway's
/// threshold underfoot.
///
/// The shortcuts, printed: the base set down whole, its bank charged; the sleeper stood before each booth, their health set.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/BoothTest.tscn
/// </summary>
public partial class BoothTest : FocusScene
{
    const string Booth = "healing-booth";

    protected override double WatchdogMinutes => 10;

    Game.Game _game;
    Driver _drive;
    Sleeper A => _game.Local;

    protected override IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Quiet(_game);
        GD.Print($"world: {_game.World}");
        if (_game.PodOf(A) is { Open: false }) foreach (int x in _drive.Tap(Key.F)) yield return x;

        Progress p = A.Progress;
        ItemDef item = _game.Zone.Data.Items.BlockItem(Booth);
        bool OnTree() => p.Nodes.Any(n => n.Id == item.Id);
        bool before = p.ItemAllowed(item), tree = OnTree();
        int points = p.Points;
        A.Pack.Storage.Add(item.Id, 1);
        Check(!before && !tree && p.ItemAllowed(item) && !OnTree() && p.Points == points && p.State.Unlocked.Contains(item.Id),
            $"not on the tree and locked; one picked up opens its recipe, for no points ({(before ? "open" : "locked")} before, {(p.ItemAllowed(item) ? "open" : "locked")} after; on the tree {tree}, {OnTree()})");

        BlockType t = _game.Zone.Data.Catalogue.Type(Booth);
        Vessel v = Base();
        A.Body.PlaceAboard(v, new N.Vector3(0f, 0.55f, 0f));
        foreach (int x in _drive.UntilSettled()) yield return x;
        double cost = -t.Power * v.Power.Rules.SendSeconds, full = A.Suit.Sim.Data.Vitals.Health.Max;

        // E at one, hurt or not: what it offered, the health it left and what it took from the bank past its leak.
        (string Prompt, double Health, double Paid) used = default;
        IEnumerable<int> Use(int style, double health)
        {
            foreach (int x in At(v, style)) yield return x;
            A.Suit.Vitals.Health = health;
            double was = v.Power.ChargeMJ;
            string prompt = _game.UsePrompt();
            foreach (int x in _drive.Tap(Key.E)) yield return x;
            used = (prompt, A.Suit.Vitals.Health, was - v.Power.ChargeMJ);
        }
        string Seen() => $"\"{used.Prompt}\", {used.Health:F0} of {full:F0} health, {used.Paid:F3} of {cost:F3} MJ";
        bool Nothing(double health) => used.Health <= health + 1 && used.Paid < cost / 2;
        for (int k = 0; k < t.StyleCount; k++)
        {
            foreach (int x in Use(k, full * 0.2)) yield return x;
            Check(used.Prompt == "E  Heal" && used.Health > full - 1 && Math.Abs(used.Paid - cost) < cost * 0.1, $"hurt, E at look {"ABC"[k]} heals at once, off the bank: {Seen()}");
            Shot($"booth-{"abc"[k]}");
        }
        foreach (int x in Use(0, full)) yield return x;
        Check(Nothing(full), $"with nothing to heal it takes nothing: {Seen()}");
        v.PowerOn = false;
        foreach (int x in Use(0, full * 0.2)) yield return x;
        Check(Nothing(full * 0.2), $"switched off it does nothing: {Seen()}");
        Shot("booth-a-off");
        v.PowerOn = true;
        v.Power.ChargeMJ = cost / 2;
        foreach (int x in Use(0, full * 0.2)) yield return x;
        Check(Nothing(full * 0.2), $"short of charge it does nothing: {Seen()}");

        if (DisplayServer.GetName() != "headless")
        {
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            foreach (int x in See(v, new(2.6f, 0.55f, -1.5f), new(-1.5f, 1.6f, 3f), "booths")) yield return x;
            foreach (int x in See(v, new(0.5f, 0.55f, -0.3f), new(0.5f, 1.2f, -4f), "doorway")) yield return x;
            foreach (int x in See(v, new(0.5f, 0.55f, -2.85f), new(0.5f, 0.5f, -3.15f), "threshold")) yield return x;
        }
        _game.QueueFree();
        yield return 0;
    }

    /// <summary>The sleeper stood before a look's front, looking at it.</summary>
    IEnumerable<int> At(Vessel v, int style)
    {
        float x0 = Column(style);
        foreach (int x in See(v, new(x0, 0.55f, 1.4f), new(x0, 1.7f, 3f), null)) yield return x;
    }

    IEnumerable<int> See(Vessel v, N.Vector3 from, N.Vector3 at, string shot)
    {
        A.Body.PlaceAboard(v, from);
        foreach (int x in _drive.Wait(20)) yield return x;
        foreach (int x in _drive.LookAt(v.ToWorld(at), 20)) yield return x;
        foreach (int x in _drive.Wait(10)) yield return x;
        if (shot != null) Shot(shot);
    }

    static int Column(int style) => (style - 1) * 3;

    /// <summary>A room open to the sky: the three looks along its back wall, an open door in its front, a core and a charged capacitor.</summary>
    internal static Structure BaseOf(Catalogue cat)
    {
        var s = new Structure(cat) { Name = "Booth base", Mode = CoreMode.Base };
        for (int x = -5; x <= 5; x++)
        for (int z = -4; z <= 4; z++)
        for (int y = 0; y <= 3; y++)
            if (y == 0 || ((z == 4 || z == -3) && !(z == -3 && x is 0 or 1 && y <= 2))) s.Set(new Int3(x, y, z), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(-5, 1, -1), Building.Make(s, cat.CoreType), Claim.Sleepers);
        void Put(string id, Int3 low, int rot, int style = 0, BlockFlags flags = BlockFlags.None)
        {
            var (a, b) = LivingTest.At(s, cat.Type(id), low, rot, style);
            b.Flags |= flags;
            if (Building.Place(s, a, b, Claim.None) is var why && why != PlaceError.None) throw new InvalidOperationException($"set-up: the base's {id}: {why}");
        }
        BlockType booth = cat.Type(Booth);
        for (int k = 0; k < booth.StyleCount; k++) Put(Booth, new Int3(Column(k), 1, 3), GreySheetTest.Facing(booth.Styles[k]), k);
        Put("capacitor-t1", new Int3(5, 1, -1), Orientations.Identity);
        Put("door-plain-2x2x1", new Int3(0, 1, -3), Orientations.Identity, 0, BlockFlags.Open);
        s.DirtyChunks.Clear();
        return s;
    }

    /// <summary>The booths' room (<see cref="BaseOf"/>) set down by the start.</summary>
    Vessel Base()
    {
        Structure s = BaseOf(_game.Zone.Data.Catalogue);
        Vessel v = Vessel.SpawnBase(_game.Zone, TestRows.Ours(s), (new Playthrough(_game).FlatSpot(_game.Start + new Vector3(-45f, 0f, 0f), 0f, span: 8f) + Vector3.Up * 4f).ToNumerics(), 0f);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        GD.Print($"  (set-up: {v.Name} set down whole, its bank charged: {v.Power.CapacityMJ:F1} MJ)");
        return v;
    }

    /// <summary>The last frame drawn, when there is a window, to the folder given (--dir=).</summary>
    void Shot(string name)
    {
        string dir = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--dir="))?["--dir=".Length..];
        if (dir == null || DisplayServer.GetName() == "headless") return;
        Error err = GetViewport().GetTexture().GetImage().SavePng($"{dir}/{name}.png");
        GD.Print(err == Error.Ok ? $"  shot {name}" : $"  could not save {name}: {err}");
    }
}
