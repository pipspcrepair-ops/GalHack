using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Surface;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using N = System.Numerics;

namespace Slice.Vessels;

public sealed partial class Vessel
{
    /// <summary>The ID of the craft <see cref="WarmUp"/> makes: one of its own, so it takes none of its world's count and every ID after it is as it was.</summary>
    public const ulong WarmUpId = ulong.MaxValue;

    /// <summary>
    /// A small craft rolled, the first few spots looked at that it might stand on and the plants in its way asked for, and the craft put together in the world
    /// once, switched to a base and back, let break a tree that isn't there and broken up itself, far over it where no one sees, and taken out again, while the game is still loading: the first of each costs several times any other (the runtime
    /// compiles its code then), so it is paid here, not as the first craft is placed or the first visiting ship looks for its landing. Nothing of it
    /// is left in the world, nothing there is changed, and no roll of the world's is used.
    /// </summary>
    public static void WarmUp(SurfaceZone zone, Construction.BuildTool tool)
    {
        var clock = Stopwatch.StartNew();
        Structure s = null;
        for (int seed = 0; seed < 8 && s == null; seed++) s = SmallCraft.Roll(zone.Data.Catalogue, CraftRole.Trader, CraftStyle.Freeholder, seed, zone.Physics.Zone.Strength);
        if (s == null) return; // (no craft can be rolled for this gravity: none will visit either)
        double rolled = clock.Elapsed.TotalMilliseconds;
        tool.WarmUp(s);
        double sited = clock.Elapsed.TotalMilliseconds;
        Vessel v = Spawn(zone, s, zone.Start.ToNumerics() + new N.Vector3(0f, 5000f, 0f), 0f, landed: false, id: WarmUpId);
        // Anchored, set to fly again and flown a tick, held in the ground and free of it: a switch of mode is one tick as well.
        v.SwitchMode(CoreMode.Base);
        v.Anchor();
        v.SwitchMode(CoreMode.Flight);
        foreach (bool held in new[] { true, false })
        {
            v.Controller.Held = held;
            v.Controller.Drive(zone.Physics, v.Body, 1f / 60f);
            v.Binding.Move(zone.Host, 1f / 60f);
        }
        // And a painted piece on it: a coat has a shader of its own, 50 to 60 ms of the frame the first sign is stood up in, or the first piece painted.
        if (v.AddDeco("sign-plate", Int3.Zero, 0, new[] { Int3.Zero }, Transform3D.Identity) is { } sign)
        {
            sign.Coats[0] = new Paint();
            DecoPaint.Show(sign);
        }
        zone.WarmUpFelling(); // (what it broke doing so)
        // And struck, a piece of it cut off, by the way a crash goes in play: the first of those took 60 ms more than the next, in the very tick a wreck breaks up.
        v.Hits.TakeAt(v.Body, v.Body.Integrity * 0.1f, v.Body.WorldPoint(s.Bounds().Item1.ToVector3() * s.Grid.CellSize), N.Vector3.UnitY);
        v.Hits.Flush();
        List<Int3> end = s.Blocks().Where(b => !s.TypeOf(b.block).IsCore).OrderByDescending(b => b.pos.Z).Take(8).Select(b => b.pos).ToList();
        if (end.Count > 0) v.BreakOff(new[] { Connectivity.Extract(s, end, s.Name) });
        v.Part(int.MaxValue);
        v.ApplyEdits();
        v.DepthBelow(); // (and the land under it read, as it is for one that comes down with nobody near)
        foreach (Vessel part in zone.Vessels.Where(o => o.Id > WarmUpId - 1000).ToList()) // (what broke off it has the next ones down)
        {
            (Node hull, Node drawn) = (part.Node, part.Drawn);
            zone.Remove(part);
            hull.Free(); // (now, not as the frame ends: no tick finds it, and no picture)
            drawn.Free();
        }
        GD.Print($"a craft made and measured once while loading, in {clock.Elapsed.TotalMilliseconds:F0} ms ({rolled:F0} to roll it, {sited - rolled:F0} to look at some spots)");
    }
}
