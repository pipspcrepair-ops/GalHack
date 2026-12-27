using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Poi;
using Slice.Start;
using Slice.Surface;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// The bunker's points the tests walk to and look at: each read off its structure, wherever that stands now; what belongs to its site
/// (its mound, the ground it was dug into, its ways out and what it looks at) off the site.
/// </summary>
public static class BunkerPoints
{
    const float Cell = BuriedPlan.Cell, Floor = BuriedPlan.Floor, WellMid = BuriedPlan.WellMid;

    extension(Bunker b)
    {
        public int Steps => b.Site.Buried.Steps;

        /// <summary>A point in its own frame (metres; x starboard, y up from the floor block's centre, -z out of the door) in the world.</summary>
        public Vector3 At(Vector3 local) => b.Ruin.ToWorld(local.ToNumerics());

        /// <summary>The middle of its cryopods' room's floor.</summary>
        public Vector3 RoomCentre => b.At(new Vector3(0f, Floor, 0f));
        public Vector3 Door => b.At(new Vector3(WellMid, Floor, BuriedPlan.WellZ * Cell));
        /// <summary>The door block in its way out.</summary>
        public GalHack.Structures.Int3 DoorBlock => b.DoorIn(BuriedPlan.Out);

        /// <summary>The door block standing in one of its doorways.</summary>
        public GalHack.Structures.Int3 DoorIn(BuriedPlan.Doorway d) =>
            b.Ruin.Structure.TryGetBlock(new(d.X, 1, d.Z), out var at, out var door) && b.Ruin.Structure.TypeOf(door).IsDoor ? at
                : throw new InvalidOperationException($"no door stands in the bunker's doorway {d}");

        /// <summary>In the cryopods' room, 2 m in front of its way out's door: near enough for it to open, out of its way, and out of the pods'.</summary>
        public Vector3 BeforeDoor => b.Beside(BuriedPlan.Out, -2f);

        /// <summary>On the floor before the middle of one of its doorways: this far out of the cryopods' room from it, or into it (below 0).</summary>
        public Vector3 Beside(BuriedPlan.Doorway d, float outward) => b.At(d.Side ? new Vector3(d.X * Cell + MathF.Sign(d.X) * outward, Floor, (d.Z + 0.5f) * Cell) : new Vector3((d.X + 0.5f) * Cell, Floor, d.Z * Cell - outward));

        /// <summary>The doorway of the side room a point of the world is in; null anywhere else.</summary>
        public BuriedPlan.Doorway? SideDoor(Vector3 p)
        {
            float x = b.Ruin.Body.InParentToLocal(p.ToNumerics()).X;
            foreach (BuriedPlan.Doorway d in BuriedPlan.Doors)
                if (d.Side && x * MathF.Sign(d.X) > MathF.Abs(d.X) * Cell) return d;
            return null;
        }

        /// <summary>On a step of its stairs, on its lower tread (the nearer the door).</summary>
        public Vector3 OnStep(int k) => b.At(new Vector3(WellMid, Floor + (k - 0.5f) * Cell, BuriedPlan.StepZ(k) + 0.2f));

        public Vector3 StairTop => b.At(new Vector3(WellMid, Floor + b.Steps * Cell, BuriedPlan.StepZ(b.Steps) - Floor));

        /// <summary>A point on the ground beyond the way out: this far on from it, and to starboard.</summary>
        public Vector3 Ahead(float metres, float side = 0f) => b.At(new Vector3(side, Floor + b.Steps * Cell, BuriedPlan.StepZ(b.Steps) - 4f - metres));

        /// <summary>The walk from a cryopod to the open air, waypoint by waypoint (and back in, reversed).</summary>
        public IReadOnlyList<Vector3> WayOut(CryoPod from)
        {
            var w = new List<Vector3> { from.Front, b.BeforeDoor, b.Door, b.At(new Vector3(WellMid, Floor, BuriedPlan.StepZ(0))) };
            for (int k = 4; k < b.Steps; k += 4) w.Add(b.At(new Vector3(WellMid, Floor + k * Cell, BuriedPlan.StepZ(k) - Floor)));
            w.Add(b.StairTop);
            w.Add(b.Outside);
            return w;
        }

        /// <summary>The middle of each of its floor's cells (its rooms', the stairwell's: a step's lower tread), in the world.</summary>
        public IEnumerable<Vector3> Floors() => (b.Site.Buried with { Origin = N.Vector3.Zero, Heading = 0f }).Floors().Select(f => b.Ruin.ToWorld(f));

        /// <summary>Its footprint as a flat rectangle (its rooms and stairwell together): its middle, the direction of its own X, and its half sizes along X and Z.</summary>
        public (Vector3 Centre, Vector3 Along, float HalfX, float HalfZ) Footprint()
        {
            BuriedPlan.Box all = BuriedPlan.Extent; // the stairwell is narrower than the rooms
            float z0 = BuriedPlan.StepZ(b.Steps) - Floor;
            var mid = new Vector3((all.X0 + all.X1) * 0.5f, 0f, (z0 + all.Z1) * 0.5f);
            return (b.At(mid), b.At(mid + Vector3.Right) - b.At(mid), (all.X1 - all.X0) * 0.5f, (all.Z1 - z0) * 0.5f);
        }

        // ---- Its site ------------------------------------------------------------------------------

        /// <summary>Whether a point (at any height) is over the rooms or stairwell its site was dug out for, or within a margin of them.</summary>
        public bool Over(Vector3 p, float margin) => b.Site.Buried.Over(p.ToNumerics(), margin);

        /// <summary>Whether a point of a world is down in what its site there was dug out for: over it, and under the ground's surface.</summary>
        public bool Below(Vector3 p, SurfaceZone zone) => zone.StartSite == b.Site && b.Over(p, 0f) && p.Y < zone.Grounds.Natural(p.X, p.Z) - 0.8f;

        /// <summary>Whether a point (at any height) is on its site's block of ground or within a margin of it.</summary>
        public bool OnMound(Vector3 p, float margin) => b.Site.Buried.OnMound(p.ToNumerics(), margin);

        /// <summary>The directions from the way out a person can walk 60 m.</summary>
        public IReadOnlyList<Vector3> Ways => b.Site.Buried.Ways.Select(w => w.ToGodot()).ToList();

        /// <summary>The place the way out looks at is still in view from it.</summary>
        public bool SeesPoi(SurfaceZone zone) => b.Landmark is Vector3 l && PoiSiting.LineOfSight((x, z) => zone.Grounds.Natural(x, z), (b.Outside + Vector3.Up * 1.6f).ToNumerics(), l.ToNumerics());

        /// <summary>What of the planet's (places, ruins, wrecks, roads, rail, power, town, city, ore tells) stands on or by its site: in its clear circle.</summary>
        public IEnumerable<string> Crowding(SurfaceZone zone)
        {
            var (x, z) = b.Site.Center;
            return zone.Planet.Occupants(x, z, b.Site.Stamp.Clear, besides: b.Site);
        }
    }
}
