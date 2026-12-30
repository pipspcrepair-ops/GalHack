using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;

namespace Slice.Places;

/// <summary>
/// What has gone from a world's play and is still to be freed (a place dropped, a wreck nobody is near): nothing of it collides, runs or is met
/// any more, and it is freed a node at a time within the frame's loading allowance. Freed whole, a city block's thousands of nodes were one frame's
/// 100 ms and more. One line for all of a world's, in the order it went.
/// </summary>
public sealed class GoingDown
{
    sealed class Going
    {
        public Node Root;
        public string Name;
        public Action Done;
        public double Ms, Worst;
        public int Pieces;
    }

    readonly List<Going> _going = new();

    /// <summary>What was freed: its main-thread ms in all, the pieces, the longest piece (checks read and clear it).</summary>
    public static readonly List<(string Name, double Ms, int Pieces, double Worst)> TakenDown = new();

    /// <summary>Nothing left to free.</summary>
    public bool Idle => _going.Count == 0;

    /// <summary>One more to free, out of play already. <paramref name="done"/>: once the last of it is gone.</summary>
    public void Add(Node root, string name, Action done = null) => _going.Add(new Going { Root = root, Name = name, Done = done });

    /// <summary>Frees some of it: from the last child down (one holding many is opened up first), so no frame frees more than a small subtree.</summary>
    public void Step()
    {
        if (_going.Count == 0) return;
        var clock = Stopwatch.StartNew();
        double budget = Math.Max(PlanetSurface.Fx.LoadBudget.Left(1.0), 0.001);
        while (_going.Count > 0 && clock.Elapsed.TotalMilliseconds < budget)
        {
            Going g = _going[0];
            double began = clock.Elapsed.TotalMilliseconds;
            Node n = g.Root;
            while (n.GetChildCount() > 0 && n.GetChild(n.GetChildCount() - 1) is Node last && last.GetChildCount() > 16) n = last;
            bool done = n == g.Root && g.Root.GetChildCount() == 0;
            Node next = done ? g.Root : n.GetChild(n.GetChildCount() - 1);
            // A body holding a room's worth of shapes (as shape owners, not nodes) gives them up 16 at a time first.
            var owners = next is CollisionObject3D body ? body.GetShapeOwners() : null;
            if (owners is { Length: > 16 })
            {
                done = false;
                for (int i = 0; i < 16; i++) ((CollisionObject3D)next).RemoveShapeOwner((uint)owners[owners.Length - 1 - i]);
            }
            else next.Free();
            double step = clock.Elapsed.TotalMilliseconds - began;
            (g.Ms, g.Worst) = (g.Ms + step, Math.Max(g.Worst, step));
            g.Pieces++;
            if (!done) continue;
            _going.RemoveAt(0);
            TakenDown.Add((g.Name, g.Ms, g.Pieces, g.Worst));
            g.Done?.Invoke();
        }
        PlanetSurface.Fx.LoadBudget.Spend(clock.Elapsed.TotalMilliseconds);
    }
}
