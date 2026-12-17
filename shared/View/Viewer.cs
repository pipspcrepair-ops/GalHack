using Godot;

namespace GalHack.View;

/// <summary>
/// The camera a node is seen through (ARCHITECTURE.md rule 12: only the view reads the local viewer). Each world in play is a
/// Godot world of its own, and the view draws one of them by taking its World3D; a node asking its own viewport for a camera
/// gets its world's holder, which has none. This is the one way to ask.
/// </summary>
public static class Viewer
{
    /// <summary>The meta a node lent into another world's picture carries: the World3D it is drawn in (<see cref="Loan"/>).</summary>
    public static readonly StringName LentTo = "lent_to";

    /// <summary>
    /// The camera drawing a node, or null when nothing on this machine draws it (no viewer): the view's camera to a node of the
    /// drawn world, or of a node lent into it; null to a node of a world not drawn, never a camera of another world's frame.
    /// </summary>
    public static Camera3D Of(Node n)
    {
        Viewport own = n != null && n.IsInsideTree() ? n.GetViewport() : null;
        if (own == null) return null;
        // The view: the nearest viewport out from the node's own with a camera (its own, where there are no worlds of their own).
        Viewport view = own;
        Camera3D camera = view.GetCamera3D();
        while (camera == null)
        {
            view = view.GetParent()?.GetViewport();
            if (view == null) return null;
            camera = view.GetCamera3D();
        }
        World3D drawn = view.FindWorld3D();
        if (view == own || own.FindWorld3D() == drawn) return camera;
        for (Node a = n; a != null && a != own; a = a.GetParent())
            if (a.HasMeta(LentTo) && a.GetMeta(LentTo).AsGodotObject() == drawn) return camera;
        return null;
    }
}
