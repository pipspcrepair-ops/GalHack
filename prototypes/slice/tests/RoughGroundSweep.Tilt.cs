using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using GalHack.Structures;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// What each press of PLACE gives a craft on legs (T4.5, --part=place,press; --stands=file from the same stands as another run): level, turned to its slope or refused. Its figures only, no check. And how
/// a craft turned any way stands over a spot by a look of its own, for the tests that compare with it.
/// </summary>
public partial class RoughGroundSweep
{
    /// <summary>The step between two turns tried, degrees; and how many ways round it may lean.</summary>
    const float TurnStep = 0.5f;
    const int Ways = 32;

    /// <summary>What each press of PLACE gave (--part=place,press): "level", "turned", "turned, a foot over the ground", or why it gave none; and how far those turned are, degrees.</summary>
    readonly Dictionary<string, List<float>> _presses = new();

    /// <summary>One press of PLACE for a craft on legs, as it is in the game now.</summary>
    void Pressed(Game.Game game, WorldChoice world, Structure plan)
    {
        SurfaceZone z = game.Zone;
        var stands = new Standing(plan, new StructureVessel(plan, z.Data.Handling).Legs, z.Data.Rules.Build.CraftGap);
        if (stands.Legs.Count == 0) return;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        bool found = game.Builder.FindSite(plan, out Transform3D at, out string why);
        double ms = clock.Elapsed.TotalMilliseconds;
        float lean = found ? Mathf.RadToDeg(MathF.Acos(Math.Clamp(at.Basis.Y.Y, -1f, 1f))) : 0f, gap = found ? stands.On(Underfoot.Ground(z), at.Basis, at.Origin.X, at.Origin.Z)?.Gap ?? 0f : 0f;
        string how = !found ? why : $"{(lean < 0.05f ? "level" : "turned")}{(gap > 0.03f ? ", a foot over the ground" : "")}";
        if (!_presses.TryGetValue(how, out var all)) _presses[how] = all = new();
        all.Add(lean);
        if (gap > 0.03f || why == "NO LEVEL GROUND AHEAD") GD.Print($"press |   {world.Kind}: {Hangs(z, plan, stands, game.Survivor.WorldFeet, game.Survivor.Yaw, found ? at : null)}");
        GD.Print($"press | {world.Seed} {plan.Name} from {game.Survivor.WorldFeet:F0} facing {game.Survivor.Yaw:F2}: {how}{(found ? $", {lean:F1} degrees, {gap:F2} m" : "")}, {ms:F0} ms");
    }

    /// <summary>Why no turn has every foot down: the ground under the craft where it stands, and the least turn that would do, there and at the best of the spots PLACE looks at.</summary>
    static string Hangs(SurfaceZone z, Structure plan, Standing stands, Vector3 from, float yaw, Transform3D? stood)
    {
        const float Far = 40f;
        Underfoot under = Underfoot.Ground(z);
        // (The rule's own search, let turn it further: a look over every half degree is too coarse for feet 20 m apart.)
        float Takes(Basis level, Vector3 on, float most) => stands.Turned(under, level, on.X, on.Z, Mathf.DegToRad(most)) is { Gap: < 0.05f } s ? Mathf.RadToDeg(s.Lean) : float.PositiveInfinity;
        string Deg(float t) => float.IsInfinity(t) ? $"none under {Far:F0} degrees" : $"{t:F1} degrees";
        string here = "";
        if (stood is { } at)
        {
            var level = new Basis(Vector3.Up, at.Basis.GetEuler().Y);
            var ground = stands.Legs.Select(l => level * new Vector3(l.Hip.X, 0f, l.Hip.Z)).Select(p => z.Grounds.Top(at.Origin.X + p.X, at.Origin.Z + p.Z)).ToList();
            here = $"stands at {at.Origin:F0} over ground {ground.Max() - ground.Min():F1} m lower under one leg than under another, which takes {Deg(Takes(level, at.Origin, Far))}; ";
        }
        (float Turn, float Off) best = (Far, 0f);
        foreach (var (level, origin, _, _) in PlaceOnLegsTest.Ahead(z, plan, from, yaw))
            if (Takes(level, origin, best.Turn) is var t && t < best.Turn - 0.01f) best = (t, new Vector2(origin.X - from.X, origin.Z - from.Z).Length());
        return $"{here}of every spot ahead the least takes {(best.Turn < Far ? $"{best.Turn:F1} degrees, {best.Off:F0} m off" : Deg(float.PositiveInfinity))}";
    }

    /// <summary>--stands=file: the stands PLACE was pressed from in another run on a world (its "stand |" lines), to press from the same; null without.</summary>
    static List<(Vector3 At, float Yaw)> Kept(WorldChoice world) => Arg("stands") is not { } file ? null : System.IO.File.ReadLines(file).Where(l => l.StartsWith("stand | ")).Select(l => l[8..].Split(' '))
        .Where(w => ulong.Parse(w[0]) == world.Seed).Select(w => w[1..].Select(n => float.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).Select(n => (new Vector3(n[0], n[1], n[2]), n[3])).ToList();

    /// <summary>The least turn from level, degrees, by which a craft over a spot stands with no more than <paramref name="most"/> m left under any foot; infinite with none under <paramref name="under"/>.</summary>
    internal static float Turn(Standing stands, Func<float, float, float> top, Basis level, Vector3 at, float under, float most, out Basis lean)
    {
        lean = level;
        for (float t = 0f; t < under; t += TurnStep)
            for (int k = 0; k < (t == 0f ? 1 : Ways); k++)
            {
                float a = k * MathF.Tau / Ways;
                Basis b = new Basis(new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)), Mathf.DegToRad(t)) * level;
                if (Stood(stands, top, b, at, most).Gap > most) continue;
                lean = b;
                return t;
            }
        return float.PositiveInfinity;
    }

    /// <summary>How it stands turned any way over a spot, its legs out along its own down: its origin's height, and the most left under a foot (its hull not asked once its feet leave more than <paramref name="most"/>).</summary>
    internal static (float Y, float Gap) Stood(Standing stands, Func<float, float, float> top, Basis b, Vector3 at, float most = float.PositiveInfinity)
    {
        float least = float.NegativeInfinity, y = float.PositiveInfinity;
        Span<float> full = stackalloc float[stands.Legs.Count];
        float Over(Vector3 p) => top(at.X + p.X, at.Z + p.Z) - p.Y;
        for (int i = 0; i < full.Length; i++)
        {
            Vector3 hip = new(stands.Legs[i].Hip.X, stands.Legs[i].Hip.Y, stands.Legs[i].Hip.Z);
            least = MathF.Max(least, Over(b * hip));
            full[i] = Over(b * (hip + Vector3.Down * stands.Legs[i].Length));
        }
        foreach (float f in full) if (f >= least) y = MathF.Min(y, f);
        if (float.IsPositiveInfinity(y)) y = least;
        float Gap(ReadOnlySpan<float> feet) { float g = 0f; foreach (float f in feet) g = MathF.Max(g, y - f); return g; }
        if (Gap(full) > most) return (y, float.PositiveInfinity);
        foreach (Vector3 p in stands.Underside) y = MathF.Max(y, Over(b * p) + 0.02f);
        return (y, Gap(full));
    }

    /// <summary>Nothing solid but the ground and plants in the box it would fill, over the height it stands on (as PLACE asks it).</summary>
    internal static bool Free(SurfaceZone z, Structure plan, Basis b, Vector3 origin)
    {
        var (min, max) = plan.Bounds();
        float cell = plan.Grid.CellSize;
        Vector3 lo = (new Vector3(min.X, min.Y, min.Z) - Vector3.One * 0.5f) * cell, hi = (new Vector3(max.X, max.Y, max.Z) + Vector3.One * 0.5f) * cell;
        lo.Y = MathF.Min(lo.Y + 0.5f, hi.Y - 0.1f);
        foreach (Godot.Collections.Dictionary hit in z.Query.Overlaps(new BoxShape3D { Size = hi - lo }, new Transform3D(b, origin + b * ((lo + hi) * 0.5f)), Mask.Site, 256))
            if (hit["collider"].AsGodotObject() is Node there && there.GetParent() != z.Streamer) return false;
        return true;
    }

    void ToldPresses()
    {
        if (_presses.Count > 0) GD.Print($"press | of {_presses.Sum(p => p.Value.Count)} presses: {string.Join("; ", _presses.OrderByDescending(p => p.Value.Count).Select(p => $"{p.Value.Count} {p.Key}{(p.Value.Max() > 0.05f ? $" ({p.Value.Average():F1} degrees on average, {p.Value.Max():F1} at the most)" : "")}"))}");
    }
}
