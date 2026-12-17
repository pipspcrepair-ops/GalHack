using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using Slice.Player;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

public partial class SleeperToolTest
{
    /// <summary>
    /// A tree has hit points the gather blast wears as it wears a block (owner: "Shouldn't our sleeper tool work on trees the same
    /// way it works on blocks"): they show over the reticle, fall at the tool's block rate, the tree is felled at none, and its
    /// biomass comes in as they go. Its trunk's collider goes in the frame it falls, and it leaves a stump.
    /// </summary>
    IEnumerable<int> Tree()
    {
        GD.Print("-- a tree's hit points --");
        foreach (int x in _play.Tool(ToolMode.Gather)) yield return x;
        Vector3 feet = _game.Survivor.WorldFeet;
        // One with a solid trunk: whether its collider goes the moment it falls is checked too.
        var trunked = _game.Zone.Streamer.SolidsNear(feet, 150f).Where(s => s.solid.IsTrunk && s.solid.Fellable).Select(s => s.solid.Id).ToHashSet();
        var tree = _game.Zone.Streamer.FloraNear(feet, 150f)
            .Where(s => TreeFx.IsTree(s.Kind) && s.Variant >= 0 && trunked.Contains(s.Id) && !_game.Zone.Planet.Felled.Contains(s.Id) && MathF.Abs(s.Root.Y - feet.Y) < 30f)
            .OrderBy(s => s.Root.DistanceTo(feet)).FirstOrDefault();
        Check(tree.Id != 0, "a tree with a solid trunk stands within 150 m");
        if (tree.Id == 0) yield break;
        Vector3 side = (feet - tree.Root) with { Y = 0f };
        side = side.LengthSquared() > 0.01f ? side.Normalized() : Vector3.Right;
        _game.Survivor.PlaceOutside((tree.Root + side * 2.2f + Vector3.Up * 0.5f).ToNumerics());
        foreach (int x in _drive.Wait(60)) yield return x;
        // Its collision streamed in round it (built a few columns a frame): a minute at most.
        for (int i = 0; i < 3600 && !(_game.Zone.Streamer.SolidsReady && _game.Zone.Streamer.CollidesAt(tree.Root)); i++) yield return 0;
        // The trunk's own collider stands round its solid's centre (which a leaning or offset trunk keeps off the root).
        Vector3 stem = _game.Zone.Streamer.SolidsNear(tree.Root, 3f).Where(s => s.solid.Id == tree.Id && s.solid.IsTrunk).Select(s => s.solid.Center + s.offset)
            .DefaultIfEmpty(tree.Root + Vector3.Up).First();
        bool solid = TrunkStands(stem, tree.Id), goneThatFrame = false;
        int stumps = _game.Zone.Trees.Stumps;
        Vector3 trunk = tree.Root + Vector3.Up * 1.1f;
        foreach (int x in _drive.LookAt(trunk, 8)) yield return x;
        float max = _game.Zone.PlantMax(tree);
        string whole = _game.Visor.BlockHealth();
        Check(whole == $"{MathF.Ceiling(max):F0} / {max:F0}", $"its hit points show over the reticle: {whole ?? "nothing"} (a tree of scale {tree.Scale:F2}: {max:F1})");
        var rules = _game.Zone.Data.Rules;
        float rate = rules.Tool.Lightning.BlockPerSecond * rules.Tool.TierOf(Tool.ItemId).Shot, start = Time.GetTicksMsec() / 1000f;
        int biomass = _game.Pack["biomass"], frames = 0;
        string partway = null;
        float half = 0f;
        int halfBiomass = 0;
        while (!_game.Zone.Planet.Felled.Contains(tree.Id) && frames < 60 * 60)
        {
            _drive.Face(trunk);
            _game.Controls.Primary = true;
            yield return 0;
            frames++;
            if (_game.Zone.Planet.Felled.Contains(tree.Id)) goneThatFrame = !TrunkStands(stem, tree.Id);
            if (partway == null && _game.Zone.PlantHealth(tree).Hp <= max * 0.5f)
            {
                partway = _game.Visor.BlockHealth();
                half = frames / 60f;
                halfBiomass = _game.Pack["biomass"] - biomass;
            }
        }
        _game.Controls.Primary = false;
        foreach (int x in _drive.Wait(10)) yield return x;
        float took = frames / 60f, expected = max / rate;
        int got = _game.Pack["biomass"] - biomass;
        double yield = Math.Max(1.0, Math.Round(rules.Materials.BiomassPerPlant * Math.Clamp(tree.Scale, 0.5f, 3f))) * rules.Plants.TreeYield;
        Check(_game.Zone.Planet.Felled.Contains(tree.Id) && took > expected * 0.6f && took < expected * 1.6f,
            $"held, the blast wears it at the tool's block rate ({rate} a second): felled at none after {took:F1} s ({expected:F1} at that rate), readout halfway {partway}");
        Check(got >= Math.Floor(yield) - 1 && got <= Math.Ceiling(yield) + 1 && halfBiomass <= Math.Ceiling(yield * 0.5) + 1,
            $"its biomass comes as its hit points go: {halfBiomass} by halfway ({half:F1} s), {got} in all ({yield:F2} for the whole tree)");
        bool off = !_game.Zone.Streamer.FloraNear(tree.Root, 0.3f).Any();
        Check(solid && goneThatFrame && _game.Zone.Trees.Stumps > stumps && off,
            $"its trunk was solid ({solid}) and its collider went in the frame it fell ({goneThatFrame}); it leaves a stump ({_game.Zone.Trees.Stumps - stumps}) and is off the ground's flora ({off})");
    }

    /// <summary>
    /// Whether the tree's own collider is still at its trunk's centre: of everything a small box there overlaps (a neighbour's crown
    /// may be there too), one is this tree's, felled or not (SolidHit answers false for a felled tree, but names the solid the shape
    /// is: a shape still there is still met).
    /// </summary>
    bool TrunkStands(Vector3 stem, long id)
    {
        var q = new PhysicsShapeQueryParameters3D
        {
            Shape = new BoxShape3D { Size = new Vector3(0.1f, 1f, 0.1f) }, Transform = new Transform3D(Basis.Identity, stem), CollisionMask = GalHack.Physics.Layers.Flora,
        };
        foreach (Godot.Collections.Dictionary hit in _game.Zone.GetWorld3D().DirectSpaceState.IntersectShape(q, 32))
        {
            _game.Zone.Streamer.SolidHit((Rid)hit["rid"], (int)hit["shape"], out var solid);
            if (solid.Id == id) return true;
        }
        return false;
    }
}
