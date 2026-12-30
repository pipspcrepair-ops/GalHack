using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Surface;
using System.Diagnostics;
using N = System.Numerics;

namespace Slice.Vessels;

public sealed partial class Vessel
{
    /// <summary>The ID of the craft <see cref="WarmUp"/> makes: one of its own, so it takes none of its world's count and every ID after it is as it was.</summary>
    public const ulong WarmUpId = ulong.MaxValue;

    /// <summary>
    /// A small craft rolled, the first few spots looked at that it might stand on and the plants in its way asked for, and the craft put together in the world
    /// once, switched to a base and back and let break a tree that isn't there, far over it where no one sees, and taken out again, while the game is still loading: the first of each costs several times any other (the runtime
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
        (Node hull, Node drawn) = (v.Node, v.Drawn);
        zone.Remove(v);
        hull.Free(); // (now, not as the frame ends: no tick finds it, and no picture)
        drawn.Free();
        GD.Print($"a craft made and measured once while loading, in {clock.Elapsed.TotalMilliseconds:F0} ms ({rolled:F0} to roll it, {sited - rolled:F0} to look at some spots)");
    }
}
