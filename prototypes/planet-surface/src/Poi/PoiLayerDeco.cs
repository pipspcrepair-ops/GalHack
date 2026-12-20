using System;
using System.Linq;
using GalHack.Deco;
using GalHack.Deco.Engine;
using GalHack.Items;
using Godot;
using PlanetSurface.Infra;
using PlanetSurface.World;
using PoiGenerator.Gen;

namespace PlanetSurface.Poi;

/// <summary>
/// Alien places on the planet are dressed from the decorations library's alien set, room by room,
/// the same way the POI viewer does it: each room's size and doorways go in, the library arranges
/// its pieces. The pieces are scenery here (no collision), so they never close a way the architect
/// checked. The library is the world's own (<see cref="PlanetWorld.Deco"/>): its looks go with it.
/// </summary>
public partial class PoiLayer
{
    /// <summary>Rooms dressed on the planet so far (tests read it).</summary>
    public int DecoRooms { get; private set; }

    static bool Alien(PoiInstance inst) => (inst.Family.Style ?? "").StartsWith("alien_", StringComparison.Ordinal);

    void DressFromDecoLibrary(Node3D node, PoiInstance inst)
    {
        if (!Alien(inst)) return;
        InfraDeco deco = _world.Deco;
        var layout = inst.Layout;
        var holder = new Node3D { Name = "Deco" };
        node.AddChild(holder);
        string state = inst.State.ToString().ToLowerInvariant();
        foreach (var m in layout.Modules.Where(m => m.Kind is ModuleKind.Room or ModuleKind.Hall or ModuleKind.Vault))
        {
            var floor = m.Cells.Where(c => c.Y == m.Min.Y).ToList();
            if (floor.Count < 9) continue;
            int x0 = floor.Min(c => c.X), x1 = floor.Max(c => c.X), z0 = floor.Min(c => c.Z), z1 = floor.Max(c => c.Z);
            var room = new DecoRoom
            {
                Width = x1 - x0 + 1, Depth = z1 - z0 + 1, Height = 3f, Set = "alien", RoomId = m.Purpose, State = state,
                Seed = Hash.Of(inst.SpawnSeed, (ulong)m.Index + 1),
            };
            foreach (var d in layout.Doorways.Where(d => d.ModuleA == m.Index || d.ModuleB == m.Index))
            {
                var cells = d.Cells.Where(c => c.Y == m.Min.Y).ToList();
                if (cells.Count == 0) continue;
                PoiGenerator.Gen.Int3 c = cells.Aggregate(PoiGenerator.Gen.Int3.Min);
                float width = cells.Count;
                if (c.Z < z0) room.Doors.Add(new DecoDoor(DecoWall.North, c.X - x0 + width / 2, width));
                else if (c.Z > z1) room.Doors.Add(new DecoDoor(DecoWall.South, c.X - x0 + width / 2, width));
                else if (c.X < x0) room.Doors.Add(new DecoDoor(DecoWall.West, c.Z - z0 + width / 2, width));
                else if (c.X > x1) room.Doors.Add(new DecoDoor(DecoWall.East, c.Z - z0 + width / 2, width));
            }
            try
            {
                DecoPlan plan = deco.Poi.Dress(room);
                var view = DecoPlanView.Create(deco.Meshes, plan, collide: false, lights: false);
                view.Position = new Vector3(x0, m.Min.Y + DecoPlanView.Lift, z0);
                holder.AddChild(view);
                DecoRooms++;
            }
            catch (Exception e)
            {
                Fault($"dressing the {m.Purpose} of {inst.Family.Name} (spawn seed {inst.SpawnSeed})", e);
            }
        }
    }
}
