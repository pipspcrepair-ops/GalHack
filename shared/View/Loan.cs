using System.Collections.Generic;
using Godot;

namespace GalHack.View;

/// <summary>
/// One world's nodes drawn in another world's picture for a while, with no node moved (the seam's, root-fix task T2.2; T2.8c's
/// seam rework replaces it): their render instances put in that world's scenario, and the environment among them made that
/// world's. Whatever enters the tree under a lent node while it is lent is lent with it (the tree's NodeAdded, heard only while
/// anything is lent), so a node re-entering the tree stays where it is drawn. Returned, each goes back to its own world's
/// scenario, and the environment lent is taken back.
/// </summary>
public sealed class Loan
{
    readonly Dictionary<Node, (World3D Into, Environment Environment)> _lent = new();
    SceneTree _tree;

    /// <summary>The nodes lent now, and the world each is drawn in.</summary>
    public IEnumerable<(Node Node, World3D Into)> Nodes
    {
        get
        {
            foreach (var (n, (into, _)) in _lent) yield return (n, into);
        }
    }

    public int Count => _lent.Count;

    /// <summary>A node in the tree and everything under it (in its own world) drawn in another world's picture.</summary>
    public void Lend(Node root, World3D into)
    {
        if (_lent.TryGetValue(root, out var was) && was.Into == into) return;
        Return(root);
        root.SetMeta(Viewer.LentTo, into);
        Environment env = null;
        Point(root, into, ref env);
        _lent[root] = (into, env);
        if (env != null) into.Environment = env;
        if (_tree != null) return;
        _tree = root.GetTree();
        _tree.NodeAdded += Added;
    }

    /// <summary>A lent node back in its own world's picture, everything under it too, and the environment it lent taken back.</summary>
    public void Return(Node root)
    {
        if (!_lent.Remove(root, out var lent)) return;
        if (lent.Environment != null && lent.Into.Environment == lent.Environment) lent.Into.Environment = null;
        if (GodotObject.IsInstanceValid(root))
        {
            if (root.IsInsideTree()) Render.Returned(lent.Into, root.GetViewport().FindWorld3D()); // what it offered the picture it was lent to goes with it
            root.RemoveMeta(Viewer.LentTo);
            Environment none = null;
            if (root.IsInsideTree()) Point(root, null, ref none);
        }
        if (_lent.Count > 0 || _tree == null) return;
        _tree.NodeAdded -= Added;
        _tree = null;
    }

    /// <summary>A node's render instances, and those under it in its own world, drawn in <paramref name="into"/> (its own world's when null); the environment met noted.</summary>
    static void Point(Node n, World3D into, ref Environment env)
    {
        if (n is VisualInstance3D v) RenderingServer.InstanceSetScenario(v.GetInstance(), (into ?? v.GetWorld3D()).Scenario);
        else if (n is WorldEnvironment { Environment: { } e }) env = e;
        foreach (Node k in n.GetChildren())
            if (k is not Viewport) Point(k, into, ref env);
    }

    void Added(Node n)
    {
        if (n is not VisualInstance3D v) return;
        foreach (var (root, (into, _)) in _lent)
            if (GodotObject.IsInstanceValid(root) && root.IsAncestorOf(n) && n.GetViewport() == root.GetViewport())
            {
                RenderingServer.InstanceSetScenario(v.GetInstance(), into.Scenario);
                return;
            }
    }
}
