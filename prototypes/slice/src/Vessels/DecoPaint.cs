using System;
using System.Linq;
using GalHack.Deco.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using Slice.Surface;

namespace Slice.Vessels;

/// <summary>
/// The paint on a deco piece (owner, 21 Dec: "we need to apply colours and texture to devices and decos with a paint gun like we would a
/// construction block"): a coat for each of its six sides, drawn over the piece's own surface by a material of its own. Only a painted
/// piece has one; the rest go on sharing theirs. Its glass, its screens and its lights stay as they are.
/// </summary>
public static class DecoPaint
{
    static readonly Lazy<Shader> Coated = new(() => new Shader { Code = DecoShaders.Painted(BlockMaterials.Livery) });

    /// <summary>What a coat is to the shader: its pattern, grime, glow and stencil in one number, 0 for a bare side.</summary>
    public static int Packed(Paint? coat)
    {
        if (coat is not Paint p) return 0;
        int stencil = p.IsLamp || p.Stencil == 0 ? 0 : p.Stencil < Stencils.First ? p.Stencil - '0' + 1 : 16 + (p.Stencil - Stencils.First | p.StencilTurn << 9);
        return 1 | (p.IsLamp ? 0 : (int)p.Pattern) << 1 | p.Grime << 4 | (p.IsLamp ? (int)p.Shape : 0) << 6 | stencil << 9;
    }

    /// <summary>Draws a piece in the coats it has.</summary>
    public static void Show(DecoPlaced d)
    {
        MeshInstance3D shown = d.Node.MeshInstance;
        bool bare = d.Coats.All(c => c == null);
        Aabb box = shown.Mesh.GetAabb();
        for (int i = 0; i < shown.Mesh.GetSurfaceCount(); i++)
        {
            if (shown.Mesh.SurfaceGetMaterial(i) is not ShaderMaterial made || !DecoMaterials.IsOpaque(made)) continue;
            if (bare) { shown.SetSurfaceOverrideMaterial(i, null); continue; }
            var own = shown.GetSurfaceOverrideMaterial(i) as ShaderMaterial;
            if (own == null)
            {
                own = (ShaderMaterial)made.Duplicate();
                own.Shader = Coated.Value;
                SkyLit.Patch(own); // (it takes the sky's light as the piece's own surface does)
                own.SetShaderParameter("stencils", BlockMaterials.StencilSheet);
                own.SetShaderParameter("box_at", box.GetCenter());
                own.SetShaderParameter("box_size", box.Size);
                shown.SetSurfaceOverrideMaterial(i, own);
            }
            own.SetShaderParameter("places", Places(d));
            own.SetShaderParameter("coats", d.Coats.Select(Packed).ToArray());
            own.SetShaderParameter("coat_base", d.Coats.Select(c => (int)(c?.IsLamp == true ? c.Value.Lamp.Value.Color : c?.Base ?? 0)).ToArray());
            own.SetShaderParameter("coat_accent", d.Coats.Select(c => (int)(c?.Accent ?? 0)).ToArray());
        }
    }

    /// <summary>A direction board's places, across and down; none on any other piece.</summary>
    static Vector2I Places(DecoPlaced d) => Slice.Places.Decor.Shared.Catalogue.TryGet(d.Piece, out var piece) ? new(piece.Places.Across, piece.Places.Down) : default;

    /// <summary>Is every surface of it that takes paint drawn in the coats it has, by the sky's light, and with none but its own where it is bare?</summary>
    public static bool Drawn(DecoPlaced d)
    {
        MeshInstance3D shown = d.Node.MeshInstance;
        int[] coats = d.Coats.Select(Packed).ToArray();
        bool any = false;
        for (int i = 0; i < shown.Mesh.GetSurfaceCount(); i++)
        {
            if (!DecoMaterials.IsOpaque(shown.Mesh.SurfaceGetMaterial(i))) continue;
            any = true;
            var own = shown.GetSurfaceOverrideMaterial(i) as ShaderMaterial;
            if (coats.All(c => c == 0) ? own != null : own == null || !own.Shader.Code.Contains("sky_open(") || !own.GetShaderParameter("coats").AsInt32Array().SequenceEqual(coats)) return false;
        }
        return any;
    }

    /// <summary>
    /// Where a look first meets a piece's box, and on which of its sides (in its own frame): <paramref name="eye"/> and
    /// <paramref name="look"/> in its structure's frame. Null where it misses, or starts inside. A direction board takes a coat to each place on
    /// its front, so there it's the number of the place met; none on its rim or its back.
    /// </summary>
    public static (float Distance, Dir Side)? Met(DecoPlaced d, Vector3 eye, Vector3 look)
    {
        Transform3D into = d.Node.Transform.AffineInverse();
        Vector3 from = into * eye, along = into.Basis * look;
        Aabb box = d.Node.MeshInstance.Mesh.GetAabb();
        float enter = 0f, leave = float.MaxValue;
        Dir? side = null;
        for (int a = 0; a < 3; a++)
        {
            float lo = box.Position[a] - from[a], hi = lo + box.Size[a];
            if (MathF.Abs(along[a]) < 1e-6f) { if (lo > 0f || hi < 0f) return null; continue; }
            float near = (along[a] > 0f ? lo : hi) / along[a], far = (along[a] > 0f ? hi : lo) / along[a];
            if (near > enter) (enter, side) = (near, (Dir)(a * 2 + (along[a] > 0f ? 1 : 0)));
            leave = MathF.Min(leave, far);
        }
        if (side is not Dir s || enter > leave) return null;
        Vector2I places = Places(d);
        if (places.X == 0) return (enter, s);
        if (s != Dir.NegZ) return null;
        Vector3 at = from + along * enter; // (its front faces -z: whoever reads it has +x on their left)
        const float Rim = GalHack.Deco.DecoModels.BoardRim;
        float across = box.End.X - Rim - at.X, down = box.End.Y - Rim - at.Y;
        int i = Mathf.FloorToInt(across / GalHack.Deco.DecoModels.BoardPlace.X), j = Mathf.FloorToInt(down / GalHack.Deco.DecoModels.BoardPlace.Y);
        return i >= 0 && j >= 0 && i < places.X && j < places.Y ? (enter, (Dir)(j * places.X + i)) : null;
    }
}
