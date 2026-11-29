using GalHack.Testing;
using Godot;

namespace Saves.Tests;

/// <summary>INFO and section lines in the same style as the other prototypes' tests; checks go through <see cref="Checks"/>.</summary>
public sealed class TestLog
{
    static readonly bool _shape = Checks.Use("PASS  ", "FAIL  ", Checks.Sink.Err);

    public void Info(string what) => GD.Print($"INFO  {what}");

    public void Section(string name) => GD.Print($"\n== {name} ==");
}
