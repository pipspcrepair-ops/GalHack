using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GalHack.Testing;
using Godot;
using Slice.Ui;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The item pictures loaded as the game loads them, over and over, while the main thread keeps the renderer busy as a starting world does. With no
/// window a texture made on a worker loses its image's handle, or stops the engine; so the workers only read the files, and the main thread makes the
/// textures. Four workers read at once: one alone hits it in about one start in a hundred.
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/PictureLoadTest.tscn
/// </summary>
public partial class PictureLoadTest : Node
{
    const int Workers = 4;
    const double Seconds = 20;

    public override void _Ready()
    {
        Backstop.Limit(3);
        int files = ItemIcons.Files().Count(), sets = 0, rounds = 0;
        double longest = 0;
        var wrong = new List<string>();
        var clock = Stopwatch.StartNew();
        var reading = Enumerable.Range(0, Workers).Select(_ => Task.Run(ItemIcons.Read)).ToArray();
        while (clock.Elapsed.TotalSeconds < Seconds && wrong.Count == 0)
        {
            try
            {
                Busy();
                rounds++;
                for (int i = 0; i < Workers; i++)
                {
                    if (!reading[i].IsCompleted) continue;
                    var read = reading[i].GetAwaiter().GetResult();
                    var making = Stopwatch.StartNew();
                    new ItemIcons(read).Make(double.MaxValue);
                    longest = System.Math.Max(longest, making.Elapsed.TotalMilliseconds);
                    sets++;
                    reading[i] = Task.Run(ItemIcons.Read);
                }
            }
            catch (System.Exception e) { wrong.Add($"{e.GetType().Name}: {e.Message}"); }
        }
        Task.WaitAll(reading, 20000);
        // (The engine logs a lost handle and goes on, so it is the listener that sees it, not this thread's catch.)
        Check(wrong.Count == 0 && Thrown.Count == 0 && sets >= Workers, $"the item pictures load on workers beside a busy main thread and no object loses its handle ({sets} sets of {files}, {rounds} rounds beside them, {longest:F0} ms for a set's textures; {string.Join("; ", wrong)})");
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    /// <summary>A few of what a starting world makes: each call to the renderer empties its queue first.</summary>
    static void Busy()
    {
        var world = new Node3D();
        for (int i = 0; i < 8; i++)
        {
            var body = new Node3D { Name = "n" };
            body.AddChild(new MeshInstance3D { Mesh = new BoxMesh(), MaterialOverride = new StandardMaterial3D() });
            world.AddChild(body);
        }
        world.Free();
    }
}
