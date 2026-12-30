using System.Runtime.CompilerServices;
using Godot;

namespace Wildlife;

/// <summary>What stands close to a body, looked for each way but straight ahead: a flat face each, the way to it (X right, Y ahead: a unit) and how far off it is (Z, m; 0: nothing near).</summary>
[InlineArray(Ways)]
public struct Beside
{
    /// <summary>The ways looked, degrees from ahead.</summary>
    public const int Ways = 6;
    public static readonly float[] Degrees = [45f, -45f, 90f, -90f, 135f, -135f];

    Vector3 _wall;
}
