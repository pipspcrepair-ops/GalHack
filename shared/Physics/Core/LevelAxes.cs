using System.Numerics;

namespace GalHack.Physics;

/// <summary>
/// The axes a craft flies, hovers and stands in: those of the space it is in, turned so that what pulls on it pulls straight down them (y is up). In the zone's
/// world, and in a structure whose own core pulls, they are that space's own and nothing is turned; they differ only where something else pulls on it there
/// (the ground's pull in a carrier lying aslant with its core off).
/// </summary>
public readonly struct LevelAxes
{
    readonly Quaternion _turn;
    readonly bool _own;

    /// <summary>Up in them, in the axes of the space.</summary>
    public readonly Vector3 Up;

    /// <param name="up">against what pulls, a unit vector (<see cref="PhysicsWorld.UpOf"/>)</param>
    public LevelAxes(Vector3 up)
    {
        Up = up;
        _own = up.Y > 0.9999995f;
        _turn = _own ? Quaternion.Identity : Riding.FromTo(Vector3.UnitY, up);
    }

    /// <summary>A place or a way of the space's, in these.</summary>
    public Vector3 In(Vector3 v) => _own ? v : MathX.Unrotate(_turn, v);

    /// <summary>One of these, in the space's.</summary>
    public Vector3 Out(Vector3 v) => _own ? v : MathX.Rotate(_turn, v);

    public Quaternion In(Quaternion q) => _own ? q : Quaternion.Normalize(Quaternion.Conjugate(_turn) * q);

    public Quaternion Out(Quaternion q) => _own ? q : Quaternion.Normalize(_turn * q);
}
