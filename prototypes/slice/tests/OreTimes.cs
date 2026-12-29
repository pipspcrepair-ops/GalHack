using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics.Engine;
using Godot;
using Planets.Gen;
using PlanetSurface.Terrain;
using Slice.Game;
using Slice.Player;
using TerrainDigging.Terrain;
using static GalHack.Testing.Checks;
using static Slice.Tests.FocusScene;
using TInt3 = TerrainDigging.Terrain.Int3;

namespace Slice.Tests;

/// <summary>
/// How long the three hand tools take over a cell of every kind of ground and ore a world has, each laid bare at the foot of a shaft (set-up, printed) and
/// worked by a sleeper standing over it: OreHardnessTest's and DrillsTest's.
/// </summary>
public sealed class OreTimes
{
    readonly Playthrough Play;
    readonly Game.Game _game;

    public OreTimes(Playthrough play) => (Play, _game) = (play, play.Game);

    /// <summary>The first cell found of every kind.</summary>
    public List<(string Kind, TInt3 Cell, bool Ore)> Cells { get; private set; }

    /// <summary>What a kind of ground or ore should take (what main has for every ore: 3).</summary>
    static readonly Dictionary<string, float> Due = new()
    {
        ["soil"] = 1, ["rock"] = 2, ["deep rock"] = 3, ["ice"] = 2, ["biomass"] = 2, ["carbon-ore"] = 3, ["burnstone"] = 3, ["copper-ore"] = 3, ["gold-ore"] = 3, ["iron-ore"] = 4,
        ["magnesium-ore"] = 4, ["cobalt-ore"] = 5, ["neodymium-ore"] = 5, ["silicon-ore"] = 5, ["pentaxite"] = 5, ["starsilver-ore"] = 6, ["emberite-ore"] = 6,
        ["gravium-ore"] = 6, ["fold-crystal-raw"] = 8, ["voidglass-shard"] = 8, ["stormcore-nodule"] = 8, ["rimefire-crystal"] = 8,
    };

    public IEnumerable<int> Hand()
    {
        var each = Find(3);
        var cells = Cells = each.DistinctBy(f => f.Kind).ToList();
        GD.Print($"  (this world's: {string.Join(", ", cells.Select(c => $"{c.Kind} {Deep(c.Cell):F0} m down"))})");
        if (cells.Count(c => c.Ore) < 3) throw new InvalidOperationException("SET-UP MISS: fewer than three kinds of ore on this world");
        DepositKind known = Archetypes.For(_game.Zone.Planet.Map.Spec).Signature;
        string own = _game.Tool.OreOf(known)?.Id;
        if (cells.All(c => c.Kind != own)) throw new InvalidOperationException($"SET-UP MISS: no {known} deposit on this world a tool reaches, and it is the one it is known for");
        float pulse = _game.Zone.Data.Rules.Tool.DigInterval, rate = _game.Zone.Data.Rules.Tool.GatherRate;

        // Each on cells of its own, the sleeper standing over it.
        float slowest = 0f;
        foreach (var (tool, nth) in new[] { ("sleeper-tool", 0), ("mining-drill", 1), ("plasma-drill", 2) })
        {
            if (nth > 0)
            {
                _game.Pack.Add(tool, 1);
                foreach (int x in CoreScanStage.Hold(Play, tool, _ => { })) yield return x;
            }
            var hand = new List<(string Kind, float Took)>();
            foreach (var (kind, cell, _) in each.GroupBy(f => f.Kind).Select(g => g.Skip(nth).FirstOrDefault()).Where(f => f.Kind != null))
            {
                Vector3 mid = Mid(cell);
                foreach (int x in StandBy(kind, cell, tool)) yield return x;
                // The rock that marks a deposit stands on it: the beam breaks that first, for ore of its own, so it is gone before the cell is timed.
                int told = 0;
                for (; told < 240 && _game.Tool.OnTell; told++) foreach (int x in Play.Drive.HoldPrimary(mid, 1)) yield return x;
                if (told > 0) GD.Print($"  (the {kind} at {cell}: its deposit's marker rock broken first)");
                // So does a plant standing in the beam: it is felled, and the tool let go, before the cell is timed.
                int stems = 0;
                for (; stems < 60 * 20 && PlantAhead(); stems++) foreach (int x in Play.Drive.HoldPrimary(mid, 1)) yield return x;
                if (stems > 0)
                {
                    _game.Controls.ReleaseAll();
                    foreach (int x in Play.Drive.Wait(30)) yield return x;
                    foreach (int x in Play.Drive.LookAt(mid, 12)) yield return x;
                    GD.Print($"  (the {kind} at {cell}: a plant in the beam felled first{(PlantAhead() ? ", and one is still there" : "")})");
                }
                // (What stood in the beam is gone: the tool is on the cell itself now, or they are stood by it again.)
                if (!On(cell)) foreach (int x in StandBy(kind, cell, tool)) yield return x;
                if (!On(cell)) throw new InvalidOperationException($"SET-UP MISS: the {tool} isn't on the {kind} at {cell} from any side of it: {Where()}");
                ulong began = Godot.Engine.GetPhysicsFrames(); // (the game's own ticks: a hold of one takes more than one)
                int aside = 0, looks = 0, cut = _game.Tool.PlantsCut;
                string on = null;
                while (Godot.Engine.GetPhysicsFrames() - began < 60 * 6 && !Bare(cell))
                {
                    foreach (int x in Play.Drive.HoldPrimary(mid, 1)) yield return x;
                    looks++;
                    if (!Bare(cell) && (!_game.Tool.HasTarget || _game.Tool.Target != cell || _game.Tool.OnTell || _game.Tool.OnBlock || _game.Tool.OnPlace)) { aside++; on ??= _game.Tool.HasTarget ? $"{_game.Tool.Target} {_game.Tool.TargetLabel}" : "nothing of the ground"; }
                }
                ulong t = Godot.Engine.GetPhysicsFrames() - began;
                if (Bare(cell)) hand.Add((kind, t / 60f));
                if (aside > 0 || _game.Tool.PlantsCut > cut) GD.Print($"  (the {kind} at {cell}: {aside} looks with the tool on {on}, {_game.Tool.PlantsCut - cut} plants cut; feet {_game.Survivor.WorldFeet})");
                if (!Bare(cell))
                {
                    bool met = _game.Zone.Look(_game.Survivor, 7.5f, Mask.Work, out LookHit hit);
                    GD.Print($"  (the {kind} at {cell} never went: feet {_game.Survivor.WorldFeet}, eye {_game.Survivor.WorldEye()}, {(met ? hit.ToString() : "nothing")} ahead of it, the tool on {(_game.Tool.HasTarget ? _game.Tool.Target.ToString() : "nothing")}; it met {(_game.Tool.Met is { } on0 ? on0.ToString() : "nothing")}; what is ahead is {((hit.Collider as Node)?.GetPath().ToString() ?? "no node")}, {(_game.Zone.Streamer.IsGround(hit.Collider as GodotObject) ? "the ground's own" : "not the ground's")})");
                }
                _game.Controls.ReleaseAll();
                // (Off it most of the while, they were stood wrong; on it, and it stands yet, the tool doesn't dig it.)
                if (!Bare(cell) && aside * 2 > looks) throw new InvalidOperationException($"SET-UP MISS: the {tool} was off the {kind} at {cell} for {aside} of {looks} looks, on {on}: {Where()}");
                if (!Bare(cell)) Check(false, $"the {tool} digs the {kind} at {cell} at all: on it for {looks - aside} of {looks} looks in 6 s, and it stands ({Where()})");
                foreach (int x in Play.Drive.Wait(20)) yield return x;
            }
            Judge($"the {tool}", hand, rate * _game.Zone.Data.Rules.Tool.TierOf(tool).Rate, pulse);
            slowest = MathF.Max(slowest, hand.Where(h => h.Kind == own).Select(h => h.Took).DefaultIfEmpty(0f).Max());
        }
        Check(slowest is > 0f and < 6f, $"the deposit this world is known for digs like any other: {known}, which gives {own} ({slowest:F2} s at the slowest of the three)");
    }

    /// <summary>The tool is on the cell itself, by its own reading: for a drill that works by touch, touching it.</summary>
    bool On(TInt3 cell) => _game.Tool.HasTarget && _game.Tool.Target == cell && !_game.Tool.OnTell && !_game.Tool.OnBlock && !_game.Tool.OnPlace && !PlantAhead();

    /// <summary>Where the sleeper stands and what the tool makes of it, for a miss.</summary>
    string Where()
    {
        Vector3 feet = _game.Survivor.WorldFeet;
        string under = _game.Zone.Look(feet + Vector3.Up * 0.3f, Vector3.Down, 3f, Mask.ShotStop, out LookHit hit) ? $"{hit.Distance - 0.3f:F2} m over {hit.Thing ?? (hit.Collider as Node)?.Name.ToString() ?? "ground"}" : "over nothing";
        return $"feet {feet}, {under}; the tool on {(_game.Tool.HasTarget ? _game.Tool.Target.ToString() : "no ground")}, it met {(_game.Tool.Met is { } met ? $"{(met.Plant is { } p ? p.Kind.ToString() : met.Ground ? "ground" : "something else")} at {met.Distance:F2} m" : "nothing")}";
    }

    /// <summary>
    /// Set-up: a shaft down to the cell, and the sleeper stood on its floor beside it, from the first side the tool is on it from (or on what stands before it, a deposit's
    /// marker rock or a plant, which is broken first). None of the four: the shaft is made wider and they are gone round again. Whoever calls asks <see cref="On"/>.
    /// </summary>
    IEnumerable<int> StandBy(string kind, TInt3 cell, string tool)
    {
        Vector3 mid = Mid(cell);
        float off = tool == ToolDrawings.MiningDrill ? 0.6f : 0.9f; // (right by it for the drill that has to touch it)
        for (int wide = 1; wide <= 2; wide++)
        {
            Shaft(cell, wide, wide);
            foreach (int x in StandAt(_game, new Vector3(mid.X + 1f, 0f, mid.Z))) yield return x; // (the ground round it built first)
            for (int side = 0; side < 4; side++)
            {
                Vector3 by = mid + Vector3.Right.Rotated(Vector3.Up, side * MathF.PI / 2f) * off;
                // (On the floor as it is there, a little off its cells; or on what lies in the shaft, a slab of the world's dressing, say, from which the drill may not reach.)
                float floor = _game.Zone.Look(by + Vector3.Up * 2f, Vector3.Down, 3f, Mask.ShotStop, out LookHit on) ? on.Point.Y : mid.Y + 0.9f;
                _game.Survivor.PlaceOutside(new Vector3(by.X, floor + 0.05f, by.Z).ToNumerics());
                foreach (int x in Play.Drive.Wait(20)) yield return x;
                foreach (int x in Play.Drive.LookAt(mid, 12)) yield return x;
                if (On(cell) || _game.Tool.OnTell || PlantAhead()) yield break;
                GD.Print($"  (the {kind} at {cell}: not on it from side {side + 1} of a shaft {2 * wide + 1} wide, its floor at {floor:F2}: {Where()})");
            }
        }
    }

    public void Judge(string tool, List<(string Kind, float Took)> took, float power, float pulse)
    {
        string all = string.Join(", ", took.OrderBy(t => t.Took).Select(t => $"{t.Kind} {t.Took:F2} s"));
        // (A cell goes on the pulse that wears it through: pulses whole, and the first at once or a pulse late.)
        float Whole(string kind) => MathF.Ceiling(Due[kind] / (power * pulse) - 1e-3f) * pulse;
        var off = took.Where(t => MathF.Abs(t.Took - Whole(t.Kind)) > pulse * 1.25f + 0.05f).Select(t => $"{t.Kind} {t.Took:F2} s, due {Whole(t.Kind):F2}").ToList();
        Check(took.Count > 3 && off.Count == 0, $"{tool} digs a cell of each kind in its own time, by its hardness: {all}{(off.Count > 0 ? $" (not {string.Join("; ", off)})" : "")}");
        var wrong = took.SelectMany(a => took.Where(b => Whole(a.Kind) < Whole(b.Kind) - pulse * 1.5f && a.Took >= b.Took).Select(b => $"{a.Kind} no sooner than {b.Kind}")).ToList();
        Check(took.Count > 3 && wrong.Count == 0, $"with {tool} what is softer goes sooner, soil soonest ({(wrong.Count > 0 ? string.Join("; ", wrong) : "in order")})");
    }

    /// <summary>A plant stands where the sleeper looks, within the tool's reach of plants (a drill's, on it): it takes it before the ground behind.</summary>
    bool PlantAhead() => _game.Zone.Data.Rules.Tool.TierOf(_game.Tool.ItemId).Work != SliceRules.ToolWork.Lightning ? _game.Tool.Met is { Plant: not null }
        : _game.Zone.Look(_game.Survivor, _game.Zone.Data.Rules.Tool.CutReach + 0.5f, Mask.Plants, out LookHit on) && on.Thing is TerrainStreamer.PlantSighting;

    public static Vector3 Mid(TInt3 c) => new(c.X + 0.5f, c.Y + 0.5f, c.Z + 0.5f);
    public float Deep(TInt3 c) => _game.Zone.Grounds.Natural(c.X + 0.5f, c.Z + 0.5f) - c.Y - 0.5f;
    public bool Bare(TInt3 c) => _game.Zone.Planet.Terrain.Material(c) == CellMaterial.Air;

    string KindOf(TInt3 c) => _game.Zone.Planet.Terrain.Material(c) switch
    {
        CellMaterial.Soil => "soil",
        CellMaterial.Rock => "rock",
        CellMaterial.DeepRock => "deep rock",
        CellMaterial.Ore => _game.Tool.OreOf(_game.Zone.Planet.Source.OreKindAt(c))?.Id,
        _ => null,
    };

    /// <summary>So many cells of every kind this world has, well apart (fewer where it has no more): soil and rock under the start's flat, each ore's nearest the top in its nearest bodies.</summary>
    List<(string Kind, TInt3 Cell, bool Ore)> Find(int each)
    {
        var found = new List<(string, TInt3, bool)>();
        bool Wants(string kind) => found.Count(f => f.Item1 == kind) < each;
        bool Apart(TInt3 c) => found.All(f => Mid(f.Item2).DistanceTo(Mid(c)) > 5f); // (clear of what a pulse at the next one wears)
        Vector3 flat = Play.FlatSpot(_game.Start, 40f, span: 12f);
        foreach (string kind in new[] { "soil", "rock", "deep rock" })
            for (int k = 0; k < 900 && Wants(kind); k++)
            {
                Vector3 p = _game.Zone.Grounds.NaturalAt(flat.X + (k % 20) * 3f, flat.Z + (k / 20) * 3f);
                for (int d = 1; d < 9; d++)
                {
                    var c = new TInt3((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y) - d, (int)MathF.Floor(p.Z));
                    if (KindOf(c) == kind && Ordinary(c) && Firm(c) && Apart(c)) { found.Add((kind, c, false)); break; }
                }
            }
        float world = (float)Math.Max(_game.Zone.Planet.Width, _game.Zone.Planet.Height);
        foreach (DepositKind kind in DepositField.Holds(_game.Zone.Planet.Map.Spec).Distinct())
        {
            if (_game.Tool.OreOf(kind) is not ItemDef ore || !Wants(ore.Id)) continue;
            foreach (Vector3 at in Play.Deposits(kind, world).Take(30))
            {
                if (Play.NearestOre(at, at + Vector3.Up * 20f, kind) is not { } top) continue;
                while (Wants(ore.Id) && Around(top, ore.Id, c => Firm(c) && Apart(c), wide: 8) is { } c) found.Add((ore.Id, c, true));
                if (!Wants(ore.Id)) break;
            }
        }
        return found;
    }

    bool Ordinary(TInt3 c) => Deep(c) < 14f && _game.Zone.Planet.Terrain.Check(c, EditKind.Tool) == Verdict.Removable
        && (_game.Zone.Water == null || !_game.Zone.Water.LiquidAt(c.X + 0.5f, c.Z + 0.5f, out float top) || top < c.Y - 2f);

    /// <summary>Whether a sleeper can stand beside it: ground two deep all round it, no cave to fall into.</summary>
    bool Firm(TInt3 c)
    {
        for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) for (int y = -2; y <= 0; y++) if (Bare(new TInt3(c.X + x, c.Y + y, c.Z + z))) return false;
        return true;
    }

    /// <summary>The highest cell of a kind by a point a tool may take (one that <paramref name="suits"/>, if that is asked), or null.</summary>
    public TInt3? Around(Vector3 at, string kind, Func<TInt3, bool> suits = null, int wide = 3)
    {
        TInt3? best = null;
        for (int y = 3; y >= -5 && best == null; y--)
            for (int x = -wide; x <= wide && best == null; x++)
                for (int z = -wide; z <= wide && best == null; z++)
                {
                    var c = new TInt3((int)MathF.Floor(at.X) + x, (int)MathF.Floor(at.Y) + y, (int)MathF.Floor(at.Z) + z);
                    if (KindOf(c) == kind && Ordinary(c) && (suits == null || suits(c))) best = c;
                }
        return best;
    }

    public TInt3? Near(TInt3 was, string kind) => Around(Mid(was) + Vector3.Down, kind);

    /// <summary>Set-up: a shaft straight down to a cell's top, this many cells out each way, open to the sky; the floor beside it a cell higher left off.</summary>
    public void Shaft(TInt3 c, int x, int z)
    {
        int top = c.Y + (int)MathF.Ceiling(Deep(c)) + 4;
        var out0 = new List<TInt3>();
        for (int i = -x; i <= x; i++) for (int k = -z; k <= z; k++) for (int y = c.Y + 1; y <= top; y++) out0.Add(new TInt3(c.X + i, y, c.Z + k));
        _game.Zone.Edits.DigCells(out0.Where(p => !Bare(p)).ToList());
    }

    /// <summary>Set-up: a cutting before a cell's +z face, wide and long enough for the drill's rig, open to the sky.</summary>
    public void Cutting(TInt3 c)
    {
        int top = c.Y + (int)MathF.Ceiling(Deep(c)) + 8;
        var out0 = new List<TInt3>();
        for (int i = -6; i <= 6; i++) for (int k = 1; k <= 18; k++) for (int y = c.Y - 3; y <= top; y++) out0.Add(new TInt3(c.X + i, y, c.Z + k));
        _game.Zone.Edits.DigCells(out0.Where(p => !Bare(p)).ToList());
    }
}
