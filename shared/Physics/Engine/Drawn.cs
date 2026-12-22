using Godot;

namespace GalHack.Physics.Engine;

/// <summary>
/// Everything a body draws, under one node: its look, its effects, its lights and marks. The body's own node keeps what
/// collides (its shapes) and the space it holds (a structure's cabin), and draws nothing itself. It takes the name of what it
/// draws, so its parts read the same in a log wherever it hangs.
/// </summary>
public sealed partial class Drawn : Node3D
{
}
