using Godot;

namespace Slice.Tests;

/// <summary>What the physics holds. (A body it had no room for is <see cref="GalHack.Testing.Thrown"/>'s: it fails any run.)</summary>
public static class JoltCensus
{
    /// <summary>Collision bodies and the shapes on them in a tree (the live count a test prints before and after a change).</summary>
    public static (int Bodies, int Shapes) Census(Node root)
    {
        int bodies = 0, shapes = 0;
        void Walk(Node n)
        {
            if (n is CollisionObject3D o)
            {
                bodies++;
                foreach (uint owner in o.GetShapeOwners()) shapes += o.ShapeOwnerGetShapeCount(owner);
            }
            foreach (Node c in n.GetChildren()) Walk(c);
        }
        Walk(root);
        return (bodies, shapes);
    }
}
