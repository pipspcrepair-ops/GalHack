using Godot;

namespace Slice.Start;

/// <summary>
/// A count in our counted marks, never a numeral (owner, 15 Dec: "the block numbers we have for our symbols"; signs/README.md, "Deck and
/// zone markers"): a thin bar is 1 and a wide block is 5, added up, blocks first, then bars, left to right as they are read. Proportions
/// are the markers' (signs/tools/build_zones.py: a bar 24, a block 64, the gap 16, the marks 66 tall). What a pod or a locker is numbered
/// by, and anything else that needs a slot counted.
/// </summary>
public static class CountedMarks
{
    const float Bar = 24f, Block = 64f, Gap = 16f, Tall = 66f;

    /// <summary>
    /// The marks for a count, <paramref name="height"/> tall, laid out across a face: a node at the middle of the row, the marks standing
    /// <paramref name="proud"/> out of the face along its −z (the way the face looks), their backs on it (z 0), so nothing floats and no
    /// face of a mark lies on the face it stands on looking the same way. Each mark is a child named "Block n" or "Bar n", in reading order.
    /// </summary>
    public static Node3D Build(int count, float height, float proud, Material ink)
    {
        var marks = new Node3D { Name = "Marks" };
        float k = height / Tall, x = Width(count, height) / 2f; // from the reader's left: facing the face (along +z), their left is +x
        for (int i = 0; i < count / 5 + count % 5; i++)
        {
            bool block = i < count / 5;
            float w = (block ? Block : Bar) * k;
            marks.AddChild(new MeshInstance3D
            {
                Name = $"{(block ? "Block" : "Bar")} {i + 1}", Mesh = new BoxMesh { Size = new Vector3(w, height, proud) },
                Position = new Vector3(x - w / 2f, 0f, -proud / 2f), MaterialOverride = ink,
            });
            x -= w + Gap * k;
        }
        return marks;
    }

    /// <summary>How wide a count's marks are, <paramref name="height"/> tall.</summary>
    public static float Width(int count, float height) =>
        count <= 0 ? 0f : (count / 5 * Block + count % 5 * Bar + (count / 5 + count % 5 - 1) * Gap) * height / Tall;

    /// <summary>The count a row of marks shows (tests): 5 a block, 1 a bar.</summary>
    public static int Read(Node3D marks)
    {
        int n = 0;
        foreach (Node c in marks.GetChildren())
        {
            string name = c.Name;
            n += name.StartsWith("Block ") ? 5 : name.StartsWith("Bar ") ? 1 : 0;
        }
        return n;
    }
}
