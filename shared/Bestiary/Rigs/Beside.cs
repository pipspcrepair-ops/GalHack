using System;
using System.Runtime.CompilerServices;
using Godot;

namespace Wildlife;

/// <summary>What stands close to a body, looked for each way but straight ahead: a flat face each, the way to it (X right, Y ahead: a unit), how far off it is (Z, m; 0: nothing near), and
/// how far to that side of straight ahead it begins (W, m: the edge of an opening before them; 0: it goes right across).</summary>
[InlineArray(Ways)]
public struct Beside
{
    /// <summary>The ways looked, degrees from ahead.</summary>
    public const int Ways = 6;
    public static readonly float[] Degrees = [45f, -45f, 90f, -90f, 135f, -135f];

    /// <summary>To which side a way looks: 1 right, -1 left.</summary>
    public static float Side(int way) => MathF.Sign(Degrees[way]);

    Vector4 _wall;
}
