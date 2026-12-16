using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// The one way a device's face gets relief, for DeviceDetail's kit and the looks' sheet alike (owner, 15 Dec: "Device faces keep
/// their depth"; "Other components can follow suit"): a recess, its mouth a window cut in the face, its walls facing in and its
/// back facing out, and pieces standing on its back short of the face. The body stays a whole box behind every recess, so a face
/// with recesses in it seals as the seal table says (a recess is a dead end: "sealing is about gaps, not flatness"). Flat marks
/// (stripes, caps, a ring of light) are inlaid, not cut.
/// </summary>
public static class Relief
{
    /// <summary>
    /// A recess: its mouth the convex outline <paramref name="mouth"/> (in order round it) on a face whose outward normal is
    /// <paramref name="n"/>, its back the same outline at <paramref name="back"/>. Its window (facing out, on the face, which the
    /// mesher cuts from it), its walls (facing in) and its back (facing out).
    /// </summary>
    public static (Polygon Window, List<Polygon> Walls, Polygon Back) Cut(Vector3[] mouth, Vector3[] back, Vector3 n) =>
        (Flat(mouth, n), Sides(mouth, back, n, inward: true), Flat(back, n));

    /// <summary>
    /// A piece standing on a floor: its foot the convex outline <paramref name="foot"/> (in order round it) on a floor facing
    /// <paramref name="n"/>, its top the same outline at <paramref name="top"/>. Its sides (facing out) and its top; its foot,
    /// against the floor, is left out.
    /// </summary>
    public static List<Polygon> Stand(Vector3[] foot, Vector3[] top, Vector3 n) =>
        Sides(foot, top, n, inward: false).Append(Flat(top, n)).ToList();

    /// <summary>The sides between two copies of an outline, each facing in towards the outline's middle or out from it.</summary>
    static List<Polygon> Sides(Vector3[] a, Vector3[] b, Vector3 n, bool inward)
    {
        int k = a.Length;
        Vector3 middle = b.Aggregate(Vector3.Zero, (s, p) => s + p) / k;
        var sides = new List<Polygon>();
        for (int i = 0; i < k; i++)
        {
            Vector3[] quad = { a[i], a[(i + 1) % k], b[(i + 1) % k], b[i] };
            Vector3 towards = middle - (quad[0] + quad[1] + quad[2] + quad[3]) / 4;
            towards -= n * Vector3.Dot(towards, n);
            sides.Add(Flat(quad, inward ? towards : -towards));
        }
        return sides;
    }

    /// <summary>A flat polygon through <paramref name="points"/>, wound to face <paramref name="normal"/>.</summary>
    public static Polygon Flat(IEnumerable<Vector3> points, Vector3 normal)
    {
        var pts = points.ToArray();
        Vector3 c = Vector3.Cross(pts[1] - pts[0], pts[2] - pts[0]);
        if (Vector3.Dot(c, normal) < 0) System.Array.Reverse(pts);
        return Geometry.MakePolygon(pts.ToList(), Vector3.Normalize(normal));
    }
}
