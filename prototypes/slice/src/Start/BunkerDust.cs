using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using Godot;

namespace Slice.Start;

/// <summary>
/// The dust of a long-sealed place, lying in drifts on its structure's bare floor: a sheet just clear of the floor blocks, over the cells
/// with a floor under them and nothing standing in them, thinning out to nothing where something stands beside it. What is built there
/// takes the dust with it, and so does taking up the floor.
/// </summary>
public sealed partial class BunkerDust : MeshInstance3D
{
    /// <summary>The structure it lies in, and every cell over its floor.</summary>
    public Structure Structure;
    public HashSet<Int3> Over;
    HashSet<Int3> _bare;

    /// <summary>How far it lies clear of the floor (three times the least gap two faces keep), how far its drifts go before they repeat, and how far from what stands beside it it lies thick, m.</summary>
    const float Clear = 0.006f, Drifts = 6f, Thins = 0.5f;
    int _laid = -1;

    public override void _Ready()
    {
        CastShadow = ShadowCastingSetting.Off;
        var drift = new Gradient { Offsets = new[] { 0.4f, 0.85f }, Colors = new[] { new Color(0.52f, 0.47f, 0.40f, 0.12f), new Color(0.60f, 0.54f, 0.46f, 0.8f) } };
        MaterialOverride = new StandardMaterial3D
        {
            AlbedoTexture = new NoiseTexture2D { Width = 256, Height = 256, Seamless = true, ColorRamp = drift, Noise = new FastNoiseLite { Frequency = 0.02f, Seed = 11 } },
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, VertexColorUseAsAlbedo = true, Roughness = 1f,
        };
        Lay();
    }

    public override void _Process(double delta)
    {
        if (_laid != Structure.Version) Lay();
    }

    void Lay()
    {
        _laid = Structure.Version;
        _bare ??= new HashSet<Int3>(Over);
        if (_bare.RemoveWhere(c => Structure.TryGet(c, out Block b) && !Structure.Catalogue.KeptClear(b) || !Structure.Has(c - Int3.UnitY)) == 0 && Mesh != null) return;
        Mesh = null;
        if (_bare.Count == 0) return;
        var sheet = new SurfaceTool();
        sheet.Begin(Mesh.PrimitiveType.Triangles);
        sheet.SetNormal(Vector3.Up);
        const int Parts = 4; // (a cell's side, for the thinning out)
        var thick = new float[(Parts + 1) * (Parts + 1)];
        var corners = new[] { (0, 0), (1, 0), (1, 1), (0, 0), (1, 1), (0, 1) };
        foreach (Int3 c in _bare)
        {
            var beside = Cells.Where(d => Over.Contains(c + d) && !_bare.Contains(c + d)).ToList();
            // How thick it lies at each of the parts' corners (all of it where nothing stands beside).
            for (int i = 0; i < thick.Length; i++)
            {
                var at = new Vector2(i % (Parts + 1) / (float)Parts - 0.5f, i / (Parts + 1) / (float)Parts - 0.5f);
                float off = Thins;
                foreach (Int3 d in beside) off = MathF.Min(off, new Vector2(MathF.Max(0f, MathF.Abs(at.X - d.X) - 0.5f), MathF.Max(0f, MathF.Abs(at.Y - d.Z) - 0.5f)).Length());
                thick[i] = off / Thins;
            }
            for (int i = 0; i < Parts * Parts; i++)
                foreach (var (a, b) in corners)
                {
                    int x = i % Parts + a, z = i / Parts + b;
                    Vector3 p = new Vector3(c.X + x / (float)Parts - 0.5f, c.Y - 0.5f, c.Z + z / (float)Parts - 0.5f) * Structure.Grid.CellSize + Vector3.Up * Clear;
                    sheet.SetColor(new Color(1f, 1f, 1f, thick[x + (Parts + 1) * z]));
                    sheet.SetUV(new Vector2(p.X, p.Z) / Drifts);
                    sheet.AddVertex(p);
                }
        }
        Mesh = sheet.Commit();
    }

    /// <summary>The eight cells round a cell of the floor.</summary>
    static readonly Int3[] Cells = Enumerable.Range(0, 9).Where(k => k != 4).Select(k => new Int3(k % 3 - 1, 0, k / 3 - 1)).ToArray();
}
