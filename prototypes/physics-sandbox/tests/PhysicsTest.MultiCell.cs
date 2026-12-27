using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Claims;
using GalHack.Structures;
using PhysicsSandbox.Bridges;
using PhysicsSandbox.World;
using N = System.Numerics;
using SInt3 = GalHack.Structures.Int3;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace PhysicsSandbox;

/// <summary>
/// Blocks that span several cells, in the physics bridge (docs/one-metre-grid.md, section 2): a
/// container, a door and a thruster, each the size the catalogue gives it, collide as all of their
/// cells, and a crate dropped on the container comes to rest on its top.
/// </summary>
public partial class PhysicsTest
{
    IEnumerable<int> MultiCellBlocks()
    {
        Catalogue cat = Catalogue.LoadGameFrom(SandboxWorld.RepoRoot);
        var s = new Structure(cat) { Name = "Multi-cell pad", Mode = CoreMode.Base };
        BlockType steel = cat.Type("iron-plated"), box = cat.Type("container-t1"), door = cat.Type("door-plain-2x2x1"), jet = cat.Type("thruster-t2");
        for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
                s.Set(new SInt3(x, 0, z), Building.Make(s, x == 0 && z == 0 ? cat.CoreType : steel));
        var boxAt = new SInt3(0, 1, 0);
        bool placed = Building.Place(s, boxAt, Building.Make(s, box), Claim.None) == PlaceError.None
            & Building.Place(s, new SInt3(-2, 1, -2), Building.Make(s, door), Claim.None) == PlaceError.None
            & Building.Place(s, new SInt3(2, 1, 2), Building.Make(s, jet), Claim.None) == PlaceError.None;

        // Its colliders: every cell of each, nothing more (the deck's 25, and each block's own cells).
        float cell = s.Grid.CellSize, volume = 0f;
        foreach (var c in StructureBridge.Colliders(s))
            volume += c.Boxes.Concat(c.Doors.Where(d => !d.IsOpen).Select(d => d.Shut)).Sum(b => b.Size.X * b.Size.Y * b.Size.Z);
        static string Size(BlockType t) => $"{t.Size.X}x{t.Size.Y}x{t.Size.Z}";
        Check(placed && System.MathF.Abs(volume / (cell * cell * cell) - (25 + box.Cells + door.Cells + jet.Cells)) < 1e-3f,
            $"a {Size(box)} container, a shut {Size(door)} door and a {Size(jet)} thruster collide as all their cells ({volume / (cell * cell * cell):0.##} cells of boxes, want {25 + box.Cells + door.Cells + jet.Cells})");

        // A base on it, and a crate dropped onto the container's top.
        N.Vector3 ground = _w.Ground(-60f, 60f) + N.Vector3.UnitY * 4f;
        Ship pad = Ship.SpawnBase(_w, s, ground, 0f);
        N.Vector3 top = pad.Body.InParentPoint(StructureBridge.BlockCenter(s, boxAt, s.Get(boxAt)) + N.Vector3.UnitY * cell * 0.5f * Footprint.WorldSize(box, s.Get(boxAt).Rot).Y);
        Crate crate = Crate.Spawn(_w, top + N.Vector3.UnitY * 3f, 1);
        for (int i = 0; i < 240; i++) yield return 0;
        N.Vector3 at = crate.Body.WorldPosition;
        float rest = top.Y + crate.Kind.Size * 0.5f;
        Check(System.MathF.Abs(at.Y - rest) < 0.12f && N.Vector2.Distance(new N.Vector2(at.X, at.Z), new N.Vector2(top.X, top.Z)) < cell * 0.6f,
            $"a crate dropped on the container rests on its top, {cell * Footprint.WorldSize(box, s.Get(boxAt).Rot).Y:0} m up, not inside it (at {at.Y - top.Y:+0.00;-0.00} m from the top, want {crate.Kind.Size * 0.5f:0.00})");
        _w.Remove(crate);
        _w.Remove(pad);
    }
}
